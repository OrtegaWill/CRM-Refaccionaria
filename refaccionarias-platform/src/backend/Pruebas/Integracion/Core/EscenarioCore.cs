using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>Implementa el puerto de impedimento como lo haría otro módulo: devuelve los motivos que se le pongan.</summary>
public sealed class ImpedimentoDePrueba : IImpedimentoSuspension
{
    public IReadOnlyList<string> Motivos { get; set; } = [];

    public Guid? UltimaSucursalConsultada { get; private set; }

    public Task<IReadOnlyList<string>> MotivosAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion)
    {
        UltimaSucursalConsultada = sucursalId;
        return Task.FromResult(Motivos);
    }
}

/// <summary>
/// El anfitrión real contra MySQL 8.4 con los guiones reales del producto (<c>database/migrations</c>). Cada llamada a
/// <see cref="EnOperacionAsync{T}"/> usa un alcance nuevo, igual que una petición: conexión y contexto propios.
/// </summary>
public sealed class EscenarioCore : IDisposable
{
    private readonly FabricaAnfitrion _fabrica;

    private EscenarioCore(FabricaAnfitrion fabrica, string cadena, ImpedimentoDePrueba impedimento)
    {
        _fabrica = fabrica;
        Cadena = cadena;
        Impedimento = impedimento;
    }

    public string Cadena { get; }

    public ImpedimentoDePrueba Impedimento { get; }

    public IServiceProvider Servicios => _fabrica.Services;

    public static async Task<EscenarioCore> CrearAsync(MySqlDesechable mysql, string rutaMigraciones)
    {
        var cadena = await mysql.CrearBaseVaciaAsync();
        var impedimento = new ImpedimentoDePrueba();
        var fabrica = new FabricaAnfitrion()
            .ConConfiguracion(new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
                ["Plataforma:Migraciones:Ruta"] = rutaMigraciones,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
            })
            .ConServicios(s => s.AddSingleton<IImpedimentoSuspension>(impedimento));
        using var cliente = fabrica.CreateClient(); // arranca el anfitrión: aplica las migraciones
        var escenario = new EscenarioCore(fabrica, cadena, impedimento);
        await escenario.SembrarUsuarioDeOrigenAsync();
        return escenario;
    }

    /// <summary>
    /// Usuario que firma como origen de los cambios de las pruebas de organización, empresa y sucursal. Desde core/0002
    /// <c>creado_por</c> tiene llave foránea a <c>core_usuario</c>, así que ese usuario debe existir. Como la organización
    /// la crea la propia prueba, se inserta con la verificación de llaves apagada en esa conexión y con un resumen de
    /// contraseña que no corresponde a ninguna contraseña: no sirve para iniciar sesión.
    /// </summary>
    public static readonly Guid UsuarioDeOrigen = Guid.Parse("00000000-0000-7000-8000-0000000000a1");

    /// <summary>Segundo usuario de origen, para las pruebas que distinguen quién creó de quién cambió. Se siembra igual.</summary>
    public static readonly Guid OtroUsuarioDeOrigen = Guid.Parse("00000000-0000-7000-8000-0000000000b2");

    private async Task SembrarUsuarioDeOrigenAsync()
    {
        await using var conexion = new MySqlConnector.MySqlConnection(Cadena);
        await conexion.OpenAsync();
        foreach (var sql in new[]
        {
            "SET FOREIGN_KEY_CHECKS = 0",
            "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, creado_en) "
                + $"VALUES (UUID_TO_BIN('{UsuarioDeOrigen}'), UUID_TO_BIN(UUID()), 'origen-de-pruebas', 'Origen de pruebas', 'sin-contrasena', UTC_TIMESTAMP(3)), "
                + $"(UUID_TO_BIN('{OtroUsuarioDeOrigen}'), UUID_TO_BIN(UUID()), 'otro-origen-de-pruebas', 'Otro origen de pruebas', 'sin-contrasena', UTC_TIMESTAMP(3))",
            "SET FOREIGN_KEY_CHECKS = 1",
        })
        {
            await new MySqlConnector.MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
        }
    }

    public async Task<T> EnOperacionAsync<T>(Func<IServiceProvider, Task<T>> trabajo)
    {
        await using var alcance = _fabrica.Services.CreateAsyncScope();
        return await trabajo(alcance.ServiceProvider);
    }

    public Task<long> ContarAsync(string tabla) => ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM {tabla}");

    public async Task<T> ConsultarEscalarAsync<T>(string sql)
    {
        await using var conexion = new MySqlConnector.MySqlConnection(Cadena);
        await conexion.OpenAsync();
        var valor = await new MySqlConnector.MySqlCommand(sql, conexion).ExecuteScalarAsync();
        return (T)Convert.ChangeType(valor!, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
    }

    public void Dispose()
    {
        _fabrica.Dispose();

        // Cada base de prueba tiene su propia cadena y, por tanto, su propio grupo de conexiones: se cierran para no agotar el servidor.
        MySqlConnector.MySqlConnection.ClearAllPools();
    }
}
