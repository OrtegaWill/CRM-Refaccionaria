using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>IT-719 (AC-DEMO-03, RC-17): la lista de pantallas con datos. Prueba pura, sin base: lee <c>Datos/pantallas.json</c> y las migraciones. Literales propios (L4).</summary>
public sealed partial class PantallasJsonPruebas
{
    private static readonly string[] Maestros =
    [
        "core_modulo_habilitado", "cat_equivalencia", "cat_margen_minimo", "cat_conversion_unidad", "inv_ubicacion", "crm_segmento", "com_producto_proveedor",
        "tal_lista_verificacion", "tal_lista_verificacion_punto",
    ];

    private static readonly string[] DeHistorial =
    [
        "core_aviso", "core_aviso_lectura", "fin_saldo_inicial_carga", "fin_saldo_inicial_partida", "fin_saldo_inicial_reversa_operacion", "fin_devolucion_de_abono",
        "fin_saldo_favor", "fin_saldo_favor_aplicacion", "fin_saldo_favor_proveedor", "fin_saldo_favor_proveedor_aplicacion", "tal_verificacion_respuesta",
        "tal_control_calidad_prueba", "tal_sustitucion", "tal_linea_surtido", "com_devolucion", "com_devolucion_linea", "inv_negativo_pendiente", "pos_venta_espera",
    ];

    private static readonly string[] SinDatos =
        ["tal_cita", "core_licencia", "core_licencia_tiempo", "inv_traspaso_entrante", "inv_traspaso_entrante_linea"];

    private static JsonElement Pantallas() =>
        JsonElement.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Datos", "pantallas.json")));

    private static List<string> Exigidas(JsonElement raiz, params string[] grupos) =>
        [.. raiz.GetProperty("exigidas").EnumerateArray().SelectMany(m => grupos.Where(g => m.TryGetProperty(g, out _)).SelectMany(g => m.GetProperty(g).EnumerateArray().Select(t => t.GetString()!)))];

    [Fact]
    public void IT719_1_Cada_tabla_exigida_existe_en_las_migraciones()
    {
        var migraciones = Generador.BuscarMigraciones() ?? throw new InvalidOperationException("sin database/migrations");
        var creadas = Directory.EnumerateFiles(migraciones, "*.sql", SearchOption.AllDirectories)
            .SelectMany(f => CrearTabla().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value)).ToHashSet(StringComparer.Ordinal);
        foreach (var tabla in Exigidas(Pantallas(), "tablas", "historial"))
        {
            Assert.True(creadas.Contains(tabla), "No existe en las migraciones: " + tabla);
        }
    }

    [Fact]
    public void IT719_1_Cada_sinDatos_lleva_su_motivo()
    {
        var filas = Pantallas().GetProperty("sinDatos").EnumerateArray().ToList();
        Assert.NotEmpty(filas);
        foreach (var f in filas)
        {
            Assert.False(string.IsNullOrWhiteSpace(f.GetProperty("tabla").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(f.GetProperty("modulo").GetString()));
            Assert.True(f.GetProperty("motivo").GetString()!.Length >= 20, "Motivo corto en " + f.GetProperty("tabla").GetString());
        }
    }

    [Fact]
    public void IT719_1_Lo_que_no_tiene_escritor_ni_se_puede_sembrar_esta_en_sinDatos_y_no_en_exigidas()
    {
        var raiz = Pantallas();
        var exigidas = Exigidas(raiz, "tablas", "historial");
        var sin = raiz.GetProperty("sinDatos").EnumerateArray().Select(f => f.GetProperty("tabla").GetString()!).ToList();
        foreach (var tabla in SinDatos)
        {
            Assert.Contains(tabla, sin);
            Assert.DoesNotContain(tabla, exigidas);
        }
    }

    [Fact]
    public void IT719_1_Las_tablas_nuevas_estan_en_exigidas()
    {
        var raiz = Pantallas();
        var tablas = Exigidas(raiz, "tablas");
        var historial = Exigidas(raiz, "historial");
        foreach (var t in Maestros)
        {
            Assert.Contains(t, tablas);
        }

        foreach (var t in DeHistorial)
        {
            Assert.Contains(t, historial);
        }

        Assert.True(Maestros.Length + DeHistorial.Length >= 25);
    }

    [GeneratedRegex(@"CREATE TABLE\s+`?([a-z0-9_]+)`?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex CrearTabla();
}
