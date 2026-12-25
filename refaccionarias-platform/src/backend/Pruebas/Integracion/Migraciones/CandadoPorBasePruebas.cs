using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Migraciones;

/// <summary>IT-895: el candado de migraciones es por base y su espera no choca con el tiempo del comando.</summary>
public sealed class CandadoPorBasePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private static readonly ModuloDeclaracion Core = new("core", [], []);
    private readonly List<string> _carpetas = [];

    public void Dispose()
    {
        foreach (var carpeta in _carpetas)
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    private string CopiarGuiones()
    {
        var destino = Directory.CreateTempSubdirectory("candado-").FullName;
        _carpetas.Add(destino);
        var origen = Path.Combine(AppContext.BaseDirectory, "Migraciones", "Guiones");
        foreach (var archivo in Directory.EnumerateFiles(origen, "*", SearchOption.AllDirectories))
        {
            var relativo = Path.GetRelativePath(origen, archivo);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(destino, relativo))!);
            File.Copy(archivo, Path.Combine(destino, relativo));
        }

        return destino;
    }

    private static async Task<MySqlConnection> RetenerCandadoAsync(string cadena)
    {
        var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        var nombre = EjecutorMigraciones.NombreDelCandado(new MySqlConnectionStringBuilder(cadena).Database);
        var cmd = new MySqlCommand("SELECT GET_LOCK(@n, 0)", conexion);
        cmd.Parameters.AddWithValue("@n", nombre);
        Assert.Equal(1, Convert.ToInt32(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
        return conexion;
    }

    [Fact]
    public async Task BR_CORE_candado_de_otra_base_no_hace_esperar_a_esta()
    {
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(50));
        var baseA = await MySql.CrearBaseVaciaAsync();
        var baseB = await MySql.CrearBaseVaciaAsync();
        await using var retenida = await RetenerCandadoAsync(baseA);

        var tarea = new EjecutorMigraciones(baseB, CopiarGuiones(), new RelojSistema()).EjecutarAsync([Core], limite.Token);

        Assert.Same(tarea, await Task.WhenAny(tarea, Task.Delay(TimeSpan.FromSeconds(20))));
        Assert.NotEmpty(await tarea);
    }

    [Fact]
    public async Task BR_CORE_misma_base_se_serializa_y_la_espera_larga_no_da_Command_Timeout()
    {
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var cadena = await MySql.CrearBaseVaciaAsync();
        var retenida = await RetenerCandadoAsync(cadena);

        var tarea = new EjecutorMigraciones(cadena, CopiarGuiones(), new RelojSistema()).EjecutarAsync([Core], limite.Token);

        // Serializada: mientras otra instancia retiene el candado, la segunda no avanza. 35 s > 30 s, el tiempo por omisión del comando.
        await Task.Delay(TimeSpan.FromSeconds(35), limite.Token);
        Assert.False(tarea.IsCompleted);

        // Con pool, cerrar la conexión no la destruye y el candado seguiría tomado: se libera de forma explícita.
        var liberar = new MySqlCommand("SELECT RELEASE_LOCK(@n)", retenida);
        liberar.Parameters.AddWithValue("@n", EjecutorMigraciones.NombreDelCandado(new MySqlConnectionStringBuilder(cadena).Database));
        await liberar.ExecuteScalarAsync();
        await retenida.DisposeAsync();
        Assert.NotEmpty(await tarea);
    }
}
