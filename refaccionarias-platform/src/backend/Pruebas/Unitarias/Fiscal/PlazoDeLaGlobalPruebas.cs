using Plataforma.Compartido;
using Plataforma.Fiscal.Aplicacion.Globales;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>SPEC-FIS-001 §6.1 puntos 2 y 12: 24 horas desde el cierre del periodo para la global, con aviso antes.</summary>
public sealed class PlazoDeLaGlobalPruebas
{
    [Fact]
    public void Punto_12_el_cierre_es_la_medianoche_de_la_sucursal_y_el_plazo_son_24_horas()
    {
        var cierre = PlazoDeLaGlobal.Cierre(new DateOnly(2026, 11, 30), ZonasHorarias.Buscar("America/Mexico_City")!);

        Assert.Equal(new DateTimeOffset(2026, 12, 1, 6, 0, 0, TimeSpan.Zero), cierre);
        Assert.False(PlazoDeLaGlobal.TocaAvisar(cierre, cierre.AddHours(12).AddSeconds(-1), 12));
        Assert.True(PlazoDeLaGlobal.TocaAvisar(cierre, cierre.AddHours(12), 12));
        Assert.False(PlazoDeLaGlobal.Vencido(cierre, cierre.AddHours(24).AddSeconds(-1)));
        Assert.True(PlazoDeLaGlobal.Vencido(cierre, cierre.AddHours(24)));
    }

    [Fact]
    public void Punto_12_se_vigilan_los_ultimos_7_dias_o_el_mes_anterior()
    {
        var dias = PlazoDeLaGlobal.UltimosCerrados("diaria", new DateOnly(2026, 12, 3));
        var mes = PlazoDeLaGlobal.UltimosCerrados("mensual", new DateOnly(2027, 1, 1));

        Assert.Equal(7, dias.Count);
        Assert.Equal((new DateOnly(2026, 11, 26), new DateOnly(2026, 11, 26)), dias[0]);
        Assert.Equal((new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 2)), dias[^1]);
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), Assert.Single(mes));
    }
}
