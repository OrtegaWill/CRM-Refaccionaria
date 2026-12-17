using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>
/// IT-719 (R8, CP-DEMO-204): los maestros de las pantallas se generan dos veces sobre la misma base y la segunda no crea nada nuevo ni falla.
/// Base propia (se borra). Literales propios de tabla (L4).
/// </summary>
public sealed class PantallasConDatosPruebas : IAsyncLifetime
{
    private readonly MySqlDeLasPruebas _mysql = new();
    private string _base = string.Empty;
    private string _salida = string.Empty;
    private int _primera;
    private int _segunda;
    private string _texto = string.Empty;
    private readonly Dictionary<string, long> _antes = [];
    private readonly Dictionary<string, long> _despues = [];

    private static readonly string[] Tablas =
    [
        "cat_impuesto", "ter_tipo_unidad", "cat_equivalencia", "cat_margen_minimo", "cat_conversion_unidad", "inv_ubicacion", "crm_segmento", "com_producto_proveedor", "core_modulo_habilitado",
    ];

    public async Task InitializeAsync()
    {
        await _mysql.InitializeAsync();
        _base = await _mysql.CrearBaseAsync("pan");
        _salida = Directory.CreateTempSubdirectory("demo-pan-").FullName;
        using var limite = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var texto = new StringWriter();
        var opciones = new Opciones(_base, 3, 2, new DateOnly(2026, 9, 30), "propuesta", _salida, true, null);
        _primera = await new Generador(opciones, _mysql.Cadena, texto, texto).EjecutarAsync(limite.Token);
        foreach (var t in Tablas)
        {
            _antes[t] = await _mysql.EscalarAsync(_base, $"SELECT COUNT(*) FROM `{t}`");
        }

        _segunda = await new Generador(opciones, _mysql.Cadena, texto, texto).EjecutarAsync(limite.Token);
        foreach (var t in Tablas)
        {
            _despues[t] = await _mysql.EscalarAsync(_base, $"SELECT COUNT(*) FROM `{t}`");
        }

        _texto = texto.ToString();
    }

    public async Task DisposeAsync()
    {
        await _mysql.DisposeAsync();
        if (Directory.Exists(_salida))
        {
            Directory.Delete(_salida, true);
        }
    }

    [Fact(Timeout = 600_000)]
    public Task IT719_Los_maestros_de_las_pantallas_tienen_filas_y_repetir_no_cambia_nada()
    {
        Assert.True(_primera == 0, "Primera generación: " + _primera + " " + _texto);
        Assert.True(_segunda == 0, "Segunda generación: " + _segunda + " " + _texto);
        foreach (var t in Tablas)
        {
            Assert.True(_antes[t] > 0, "Sin filas: " + t);
            Assert.Equal(_antes[t], _despues[t]);
        }

        // IT-719 criterio 5: impuestos, tipos de unidad y segmentos del volumen; CORE y SYN son obligatorios y no llevan fila (solo los 12 opcionales).
        Assert.True(_antes["cat_impuesto"] >= 3);
        Assert.True(_antes["ter_tipo_unidad"] >= 4);
        Assert.True(_antes["inv_ubicacion"] >= 6);
        Assert.True(_antes["crm_segmento"] >= 3);
        Assert.Equal(12, _antes["core_modulo_habilitado"]);
        return Task.CompletedTask;
    }
}
