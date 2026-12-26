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
        // Sin pool: al cerrar (también si falla una aserción) la conexión muere y el candado se libera.
        var conexion = new MySqlConnection(new MySqlConnectionStringBuilder(cadena) { Pooling = false }.ConnectionString);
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
        await using var retenida = await RetenerCandadoAsync(cadena);

        var tarea = new EjecutorMigraciones(cadena, CopiarGuiones(), new RelojSistema()).EjecutarAsync([Core], limite.Token);

        // Serializada: mientras otra instancia retiene el candado, la segunda no avanza. 35 s > 30 s, el tiempo por omisión del comando.
        await Task.Delay(TimeSpan.FromSeconds(35), limite.Token);
        Assert.False(tarea.IsCompleted);

        // Se libera de forma explícita para que la segunda instancia continúe.
        var liberar = new MySqlCommand("SELECT RELEASE_LOCK(@n)", retenida);
        liberar.Parameters.AddWithValue("@n", EjecutorMigraciones.NombreDelCandado(new MySqlConnectionStringBuilder(cadena).Database));
        await liberar.ExecuteScalarAsync();
        Assert.NotEmpty(await tarea);
    }
}

/// <summary>IT-895: nombre del candado (sin base de datos).</summary>
public sealed class NombreDelCandadoPruebas
{
    [Fact]
    public void BR_CORE_nombre_largo_mide_64_y_dos_bases_con_el_mismo_principio_difieren()
    {
        var a = EjecutorMigraciones.NombreDelCandado(new string('a', 99) + "1");
        var b = EjecutorMigraciones.NombreDelCandado(new string('a', 99) + "2");

        Assert.Equal(64, a.Length);
        Assert.Equal(64, b.Length);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void BR_CORE_mayusculas_y_minusculas_dan_el_mismo_candado()
    {
        Assert.Equal(EjecutorMigraciones.NombreDelCandado("Pruebas_ABC"), EjecutorMigraciones.NombreDelCandado("pruebas_abc"));
    }
}
