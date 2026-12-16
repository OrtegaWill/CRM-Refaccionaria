using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>
/// IT-718 (D5, D7): los textos del historial de 7 días no se repiten día tras día y los prospectos que son empresa no dejan a la empresa como contacto.
/// Usa el fixture de <see cref="HistorialReducido"/> (la misma generación). Literales propios (L4).
/// </summary>
[Collection("GeneradorDemo")]
public sealed class TextosDelHistorialPruebas(HistorialReducido h) : IClassFixture<HistorialReducido>
{
    [Fact(Timeout = 600_000)]
    public async Task IT718_4_Los_hallazgos_del_taller_no_se_repiten_en_los_siete_dias()
    {
        Assert.True(h.Codigos.All(c => c == 0), "la generación del historial debía terminar bien: " + h.Errores);
        var total = await h.MySql.EscalarAsync(h.BaseA, "SELECT COUNT(*) FROM tal_hallazgo");
        var distintos = await h.MySql.EscalarAsync(h.BaseA, "SELECT COUNT(DISTINCT descripcion) FROM tal_hallazgo");
        Assert.True(total >= 3, $"las órdenes del historial debían dejar hallazgos (hay {total})"); // no todo perfil de orden llega al hallazgo (p. ej. las canceladas)
        Assert.True(distintos >= Math.Min(10, total), $"hallazgos distintos {distintos} de {total}");
        Assert.True(await h.MySql.EscalarAsync(h.BaseA, "SELECT COUNT(DISTINCT motivo_ingreso) FROM tal_orden") >= Math.Min(5, HistorialReducido.Dias), "motivos de ingreso distintos");
    }

    [Fact(Timeout = 600_000)]
    public async Task IT718_4_Ningun_contacto_de_prospecto_lleva_el_nombre_de_una_empresa()
    {
        Assert.True(h.Codigos.All(c => c == 0), "la generación del historial debía terminar bien: " + h.Errores);
        var empresas = DatosDeLaDemo.Actual.ListaDeTerceros("prospectos").Select(n => "'" + n.Replace("'", "''", StringComparison.Ordinal) + "'");
        var lista = string.Join(", ", empresas);
        var prospectosEmpresa = await h.MySql.EscalarAsync(h.BaseA, $"SELECT COUNT(*) FROM ter_tercero WHERE nombre IN ({lista})");
        Assert.True(prospectosEmpresa >= 3, "los 7 días debían crear prospectos que son empresa (días pares)");
        Assert.Equal(0, await h.MySql.EscalarAsync(h.BaseA, $"SELECT COUNT(*) FROM ter_contacto c JOIN ter_tercero t ON t.id = c.tercero_id WHERE t.nombre IN ({lista}) AND c.nombre IN ({lista})"));
        Assert.Equal(prospectosEmpresa, await h.MySql.EscalarAsync(h.BaseA, $"SELECT COUNT(*) FROM ter_contacto c JOIN ter_tercero t ON t.id = c.tercero_id WHERE t.nombre IN ({lista}) AND c.puesto IS NOT NULL"));
    }
}
