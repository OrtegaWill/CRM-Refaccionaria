using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal;
using Plataforma.Compartido.Modulos;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>Anfitrión de sucursal en memoria, con módulos de prueba opcionales.</summary>
public sealed class FabricaAnfitrion : WebApplicationFactory<Program>
{
    private readonly IModulo[] _modulosExtra;
    private ModuloDelProducto[] _delProductoExtra = [];
    private Action<IServiceCollection>? _servicios;
    private string _entorno = "Pruebas";

    /// <summary>Todo lo que el anfitrión registra mientras corre.</summary>
    public ProveedorRegistroCapturado Registro { get; } = new();

    // Por omisión no toca ninguna base: las pruebas que la necesitan la configuran con ConConfiguracion.
    /// <summary>
    /// Las cuentas de las bases desechables (IT-055). El arnés las registra al crear cada base; si una configuración usa la cadena de administrador de una base con
    /// cuentas, el servidor se conecta con la de operar y migra con la de migrar. Sin el registro (o con una sola cuenta) todo sigue como antes.
    /// </summary>
    public static MySqlDesechable? Servidor { get; set; }

    private IReadOnlyDictionary<string, string?> _configuracion = new Dictionary<string, string?>
    {
        ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
    };

    public FabricaAnfitrion(params IModulo[] modulosExtra)
    {
        _modulosExtra = modulosExtra;
    }

    public FabricaAnfitrion ConConfiguracion(IReadOnlyDictionary<string, string?> configuracion)
    {
        _configuracion = ConCuentas(configuracion);
        return this;
    }

    /// <summary>
    /// Clases de prueba que de verdad necesitan la cuenta de administrador en su anfitrión, cada una con su motivo (IT-055). Lista cerrada: toda otra prueba corre con la cuenta
    /// de operar, y si necesita más privilegios falla a la vista en lugar de volver a administrador sin avisar.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> ConAdministrador = new Dictionary<string, string>(StringComparer.Ordinal);

    private static string? ClaseConAdministrador()
    {
        if (ConAdministrador.Count == 0)
        {
            return null;
        }

        foreach (var marco in new System.Diagnostics.StackTrace().GetFrames())
        {
            for (var tipo = marco.GetMethod()?.DeclaringType; tipo is not null; tipo = tipo.DeclaringType)
            {
                if (ConAdministrador.ContainsKey(tipo.Name))
                {
                    return tipo.Name;
                }
            }
        }

        return null;
    }

    private static IReadOnlyDictionary<string, string?> ConCuentas(IReadOnlyDictionary<string, string?> configuracion)
    {
        const string clave = "Plataforma:BaseDatos:CadenaConexion";
        if (Servidor is null || !configuracion.TryGetValue(clave, out var cadena) || string.IsNullOrEmpty(cadena) || Servidor.CuentasDe(cadena) is not { } cuentas)
        {
            return configuracion;
        }

        // Se conserva el servidor y el puerto de la cadena original (una prueba puede apuntarla a un proxy): solo cambian la cuenta y su contraseña.
        string Con(string cuenta)
        {
            var de = new MySqlConnector.MySqlConnectionStringBuilder(cuenta);
            return new MySqlConnector.MySqlConnectionStringBuilder(cadena) { UserID = de.UserID, Password = de.Password }.ConnectionString;
        }

        var nueva = new Dictionary<string, string?>(configuracion) { [clave] = Con(cuentas.Operar) };
        if (configuracion.GetValueOrDefault("Plataforma:Migraciones:EjecutarAlArrancar") == "true")
        {
            nueva["Plataforma:BaseDatos:CadenaConexionMigrar"] = Con(cuentas.Migrar);
        }
        else if (ClaseConAdministrador() is not null)
        {
            // Lista cerrada (ver ConAdministrador): la única vía a la cuenta de administrador. «Nada que conceder» o «base a medias» no lo son: esas pruebas corren limitadas.
            return configuracion;
        }
        else
        {
            _ = MySqlDesechable.ConcederAhora(cadena, cuentas);
        }

        return nueva;
    }

    /// <summary>Módulos que el producto contiene pero que el anfitrión no carga: se migran igual (ADR-014 D4).</summary>
    public FabricaAnfitrion ConModulosDelProducto(params ModuloDelProducto[] modulos)
    {
        _delProductoExtra = modulos;
        return this;
    }

    /// <summary>Servicios de prueba que se suman a los del anfitrión (por ejemplo, un módulo de prueba que implementa un puerto).</summary>
    public FabricaAnfitrion ConServicios(Action<IServiceCollection> servicios)
    {
        _servicios = servicios;
        return this;
    }

    /// <summary>Entorno del anfitrión. Por omisión es el de pruebas; "Production" sirve para probar lo que el arranque exige fuera de desarrollo.</summary>
    public FabricaAnfitrion ConEntorno(string entorno)
    {
        _entorno = entorno;
        return this;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_entorno);
        builder.ConfigureAppConfiguration(c => c.AddInMemoryCollection(_configuracion));
        builder.ConfigureServices(servicios =>
        {
            servicios.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(Registro);
            _servicios?.Invoke(servicios);
            foreach (var modulo in _delProductoExtra)
            {
                servicios.AddSingleton(modulo);
            }

            foreach (var modulo in _modulosExtra)
            {
                servicios.AddSingleton(modulo);
            }
        });
    }
}
