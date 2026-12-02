using Plataforma.Catalogo.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Catalogo;

/// <summary>SPEC-CAT-001 §10, pruebas unitarias: resolución del precio vigente y redondeo con impuesto incluido y desglosado (BR-CAT-002, BR-CAT-006, BR-CAT-007).</summary>
public sealed class ReglasDePrecioPruebas
{
    private static readonly DateTimeOffset Hoy = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void BR_CAT_002_el_precio_vigente_contiene_la_fecha_con_el_inicio_incluido_y_el_cierre_excluido()
    {
        var viejo = new PrecioEnVigencia(Guid.NewGuid(), 100m, Hoy.AddDays(-10), Hoy);
        var nuevo = new PrecioEnVigencia(Guid.NewGuid(), 120m, Hoy, null);

        Assert.Equal(viejo.Id, ReglasDePrecio.ResolverVigente([viejo, nuevo], Hoy.AddSeconds(-1))!.Id);
        Assert.Equal(nuevo.Id, ReglasDePrecio.ResolverVigente([viejo, nuevo], Hoy)!.Id);
        Assert.Equal(nuevo.Id, ReglasDePrecio.ResolverVigente([nuevo, viejo], Hoy.AddYears(1))!.Id);
        Assert.Null(ReglasDePrecio.ResolverVigente([viejo, nuevo], Hoy.AddDays(-11)));
    }

    [Fact]
    public void DEC_116_4_un_precio_cancelado_nunca_es_el_vigente_y_si_hay_dos_rige_el_de_inicio_mas_reciente()
    {
        var cancelado = new PrecioEnVigencia(Guid.NewGuid(), 50m, Hoy.AddDays(-1), null, Activo: false);
        var a = new PrecioEnVigencia(Guid.NewGuid(), 100m, Hoy.AddDays(-5), null);
        var b = new PrecioEnVigencia(Guid.NewGuid(), 110m, Hoy.AddDays(-2), null);

        Assert.Equal(b.Id, ReglasDePrecio.ResolverVigente([cancelado, a, b], Hoy)!.Id);
        Assert.Null(ReglasDePrecio.ResolverVigente([cancelado], Hoy));
    }

    [Theory]
    [InlineData(100.004, Redondeo.Centavo, 100.00)]
    [InlineData(100.005, Redondeo.Centavo, 100.01)]
    [InlineData(100.49, Redondeo.Entero, 100.00)]
    [InlineData(100.50, Redondeo.Entero, 101.00)]
    [InlineData(100.24, Redondeo.Medio, 100.00)]
    [InlineData(100.25, Redondeo.Medio, 100.50)]
    [InlineData(100.74, Redondeo.Medio, 100.50)]
    [InlineData(100.75, Redondeo.Medio, 101.00)]
    public void DEC_116_6_el_redondeo_es_a_centavo_a_entero_o_a_medio(double importe, Redondeo redondeo, double esperado) =>
        Assert.Equal((decimal)esperado, ReglasDePrecio.Redondear((decimal)importe, redondeo));

    [Fact]
    public void DEC_116_6_el_ajuste_por_porcentaje_o_por_importe_se_redondea_y_puede_dar_negativo()
    {
        Assert.Equal(110m, ReglasDePrecio.Ajustar(100m, TipoDeAjuste.Porcentaje, 10m, Redondeo.Centavo));
        Assert.Equal(90m, ReglasDePrecio.Ajustar(100m, TipoDeAjuste.Porcentaje, -10m, Redondeo.Centavo));
        Assert.Equal(133.5m, ReglasDePrecio.Ajustar(123.45m, TipoDeAjuste.Importe, 10m, Redondeo.Medio));
        Assert.Equal(-1m, ReglasDePrecio.Ajustar(10m, TipoDeAjuste.Importe, -11m, Redondeo.Centavo));
    }

    [Theory]
    [InlineData(116.00, true, 100.00, 16.00, 116.00)]
    [InlineData(100.00, false, 100.00, 16.00, 116.00)]
    [InlineData(99.99, true, 86.20, 13.79, 99.99)]
    [InlineData(10.05, false, 10.05, 1.61, 11.66)]
    public void BR_CAT_007_el_impuesto_incluido_y_el_desglosado_suman_siempre_el_mismo_total_a_dos_decimales(double importe, bool incluido, double @base, double impuesto, double total)
    {
        var d = CalculoDeImpuesto.Desglosar((decimal)importe, incluido, [16m]);

        Assert.Equal((decimal)@base, d.Base);
        Assert.Equal((decimal)impuesto, d.Impuesto);
        Assert.Equal((decimal)total, d.Total);
        Assert.Equal(d.Total, d.Base + d.Impuesto);
    }

    [Fact]
    public void BR_CAT_007_sin_impuestos_el_total_es_la_base_y_con_varios_se_suman_las_tasas()
    {
        Assert.Equal(new DesgloseDePrecio(50m, 0m, 50m), CalculoDeImpuesto.Desglosar(50m, true, []));
        Assert.Equal(new DesgloseDePrecio(100m, 20m, 120m), CalculoDeImpuesto.Desglosar(100m, false, [16m, 4m]));
    }
}
