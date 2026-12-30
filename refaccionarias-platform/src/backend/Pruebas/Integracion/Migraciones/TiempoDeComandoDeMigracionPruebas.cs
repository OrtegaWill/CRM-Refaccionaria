using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Migraciones;

/// <summary>
/// IT-1279 (SPEC-INS-001: el instalador es repetible; EjecutorMigraciones): cada guion tiene su propio tiempo de comando, por omisión de 600 s y no los 30 s de MySqlConnector, para que la
/// migración inicial no se corte en un disco lento. Con el tiempo agotado el mensaje lo dice y el guion no se registra. Guiones de prueba con <c>SLEEP</c>; literales propios (L4).
/// </summary>
public sealed class TiempoDeComandoDeMigracionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private static readonly ModuloDeclaracion Core = new("core", [], []);
    private readonly List<string> _carpetas = [];

    // Un SLEEP interrumpido por el tiempo no da error en MySQL (devuelve 1): para que el tiempo agotado falle de verdad se usa una consulta que sí falla al interrumpirse.
    private const string ConsultaPesada =
        "SELECT COUNT(*) FROM information_schema.columns a, information_schema.columns b, information_schema.columns c, information_schema.columns d;";

    public void Dispose()
    {
        foreach (var carpeta in _carpetas)
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    /// <summary>Una carpeta propia con los guiones 0001 y 0002 de prueba y un tercero (<paramref name="guion"/>) que tarda lo que diga su <c>SLEEP</c>.</summary>
    private string CarpetaConGuionLento(string guion)
    {
        var destino = Directory.CreateTempSubdirectory("migraciones-").FullName;
        _carpetas.Add(destino);
        var origen = Path.Combine(AppContext.BaseDirectory, "Migraciones", "Guiones");
        foreach (var archivo in Directory.EnumerateFiles(origen, "*", SearchOption.AllDirectories))
        {
            var relativo = Path.GetRelativePath(origen, archivo);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(destino, relativo))!);
            File.Copy(archivo, Path.Combine(destino, relativo));
        }

        File.WriteAllText(Path.Combine(destino, "core", "0003_lento.sql"), guion);
        return destino;
    }

    private static Task<List<string>> OrdenesAsync(string cadena) => LeerAsync(cadena, "SELECT orden FROM core_migracion ORDER BY orden");

    private static async Task<List<string>> LeerAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(sql, conexion).ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add(Convert.ToString(lector.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!);
        }

        return filas;
    }

    [Fact(Timeout = 120_000)]
    public async Task IT1279_un_guion_que_pasa_del_tiempo_de_comando_falla_con_un_mensaje_que_lo_dice_y_no_se_registra()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var raiz = CarpetaConGuionLento(ConsultaPesada);
        var ejecutor = new EjecutorMigraciones(cadena, raiz, new RelojSistema(), tiempoDeComando: TimeSpan.FromSeconds(1));

        var ex = await Assert.ThrowsAsync<MigracionInvalidaException>(() => ejecutor.EjecutarAsync([Core]));

        Assert.Contains("0003_lento.sql", ex.Message, StringComparison.Ordinal);
        Assert.Contains("se agotó el tiempo de comando (1 s)", ex.Message, StringComparison.Ordinal);
        Assert.Contains("lentos", ex.Message, StringComparison.Ordinal);
        Assert.Equal(["1", "2"], await OrdenesAsync(cadena));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT1279_un_guion_dentro_del_tiempo_configurado_se_aplica_y_se_registra()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var raiz = CarpetaConGuionLento("SELECT SLEEP(3);");
        var ejecutor = new EjecutorMigraciones(cadena, raiz, new RelojSistema(), tiempoDeComando: TimeSpan.FromSeconds(20));

        var aplicadas = await ejecutor.EjecutarAsync([Core]);

        Assert.Equal(["core:0001", "core:0002", "core:0003"], aplicadas);
        Assert.Equal(["1", "2", "3"], await OrdenesAsync(cadena));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1279_con_el_tiempo_por_omision_un_guion_de_35_segundos_ya_no_se_corta()
    {
        // Los 30 s de MySqlConnector lo cortarían; el tiempo por omisión del ejecutor es de 600 s.
        Assert.Equal(TimeSpan.FromSeconds(600), EjecutorMigraciones.TiempoDeComandoPorOmision);
        var cadena = await MySql.CrearBaseVaciaAsync();
        // El guion deja anotado cuánto duró de verdad: un SLEEP cortado a los 30 s no daría error, pero sí una duración menor.
        var raiz = CarpetaConGuionLento("CREATE TABLE core_prueba_duracion (t0 DATETIME(6) NOT NULL, t1 DATETIME(6) NULL); INSERT INTO core_prueba_duracion (t0) VALUES (NOW(6)); SELECT SLEEP(35); UPDATE core_prueba_duracion SET t1 = NOW(6);");

        var aplicadas = await new EjecutorMigraciones(cadena, raiz, new RelojSistema()).EjecutarAsync([Core]);

        Assert.Equal(["core:0001", "core:0002", "core:0003"], aplicadas);
        Assert.Equal(["35"], await LeerAsync(cadena, "SELECT TIMESTAMPDIFF(SECOND, t0, t1) FROM core_prueba_duracion"));
    }
}
