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
        _configuracion = configuracion;
        return this;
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
