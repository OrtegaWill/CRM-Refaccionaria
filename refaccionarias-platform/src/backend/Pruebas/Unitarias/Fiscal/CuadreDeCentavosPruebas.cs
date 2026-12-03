using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Validacion;
using Xunit;
using static Plataforma.Pruebas.Unitarias.Fiscal.DatosDePrueba;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// IT-063 criterio 1: los tres ejemplos del punto 10 de SPEC-FIS-001 §6.1 y la devolución de 10 piezas de 1.03, al millonésimo, con importes escritos a mano (L4).
/// BR-CAT-006: el total del comprobante es el de la venta.
/// </summary>
public sealed class CuadreDeCentavosPruebas
{
    [Fact]
    public void BR_CAT_006_ejemplo_1_dos_descuentos_se_resuelve_moviendo_importe_y_descuento_de_la_linea_2()
    {
        var lineas = new[]
        {
            Linea(1m, 11.7325m, 0.6175m, Tasa(Iva, 16m, 1.8772m)),
            Linea(1m, 19.17m, 2.13m, Tasa(Iva, 16m, 3.0672m)),
        };

        var r = ArmadorDeIngreso.Armar(Encabezado(), lineas, 35.85m, preciosConImpuesto: false, topeDeCentavos: 2);

        Assert.Null(r.Error);
        var c = r.Comprobante!;
        Assert.Equal(0.01m, c.AjusteTotal);
        Assert.Equal((12.35m, 12.35m, 0.6175m, 11.7325m, 1.8772m), D(c.Conceptos[0]));
        Assert.Equal((21.297499m, 21.297499m, 2.127499m, 19.17m, 3.0672m), D(c.Conceptos[1]));
        Assert.Equal(-0.002501m, c.Conceptos[1].Ajuste);
        Assert.Equal((33.65m, 2.74m, 4.94m, 35.85m), (c.SubTotal, c.Descuento, c.TotalImpuestosTrasladados, c.Total));
        Assert.Equal(0m, c.Conceptos[0].Ajuste);
    }

    [Fact]
    public void BR_CAT_006_ejemplo_2_precios_con_impuesto_y_cantidades_fraccionarias_se_resuelve_moviendo_la_base()
    {
        var lineas = new[]
        {
            Linea(2.375m, 187.747845m, 0m, Tasa(Iva, 16m, 30.039655m)),
            Linea(0.125m, 26.895474m, 0m, Tasa(Iva, 16m, 4.303276m)),
        };

        var r = ArmadorDeIngreso.Armar(Encabezado(), lineas, 248.99m, preciosConImpuesto: true, topeDeCentavos: 2);

        Assert.Null(r.Error);
        var c = r.Comprobante!;
        Assert.Equal(0.01m, c.AjusteTotal);
        Assert.Equal((79.052432m, 187.749526m, null, 187.749526m, 30.039924m), D(c.Conceptos[0]));
        Assert.Equal((215.163792m, 26.895474m, null, 26.895474m, 4.303276m), D(c.Conceptos[1]));
        Assert.Equal(0.001681m, c.Conceptos[0].Ajuste);
        Assert.Equal((214.65m, null, 34.34m, 248.99m), (c.SubTotal, c.Descuento, c.TotalImpuestosTrasladados, c.Total));
    }

    [Fact]
    public void BR_CAT_006_ejemplo_3_dos_tasas_exento_y_descuento_el_paso_1_no_alcanza_y_resuelve_el_2()
    {
        var lineas = new[]
        {
            Linea(2m, 233.982m, 25.998m, Tasa(Iva, 16m, 37.43712m)),
            Linea(3.25m, 648.57m, 0m, Tasa(Ieps, 8m, 51.8856m)),
            Linea(1m, 78.91m, 0m, Exento()),
        };

        var r = ArmadorDeIngreso.Armar(Encabezado(), lineas, 1050.78m, preciosConImpuesto: false, topeDeCentavos: 2);

        Assert.Null(r.Error);
        var c = r.Comprobante!;
        Assert.Equal(-0.01m, c.AjusteTotal);
        Assert.Equal((129.99m, 259.98m, 25.998m, 233.982m, 37.43712m), D(c.Conceptos[0]));
        Assert.Equal((199.558461m, 648.564999m, null, 648.564999m, 51.8852m), D(c.Conceptos[1]));
        Assert.Equal(-0.005001m, c.Conceptos[1].Ajuste);
        Assert.Equal((78.91m, 78.91m, null, 78.91m, null), D(c.Conceptos[2]));
        Assert.Equal((987.45m, 26.00m, 89.33m, 1050.78m), (c.SubTotal, c.Descuento, c.TotalImpuestosTrasladados, c.Total));
        Assert.Equal(3, c.Traslados.Count);
    }

    [Fact]
    public void BR_FIS_003_devolucion_de_10_piezas_de_1_03_con_16_incluido_cada_egreso_es_0_887931_mas_0_142069()
    {
        for (var pieza = 1; pieza <= 10; pieza++)
        {
            var r = ArmadorDeEgreso.Armar(Encabezado("E"), [Devuelta(1m, 1.03m, Tasa(Iva, 16m, 0m))], 1.03m, topeDeCentavos: 2);

            Assert.Null(r.Error);
            var c = r.Comprobante!;
            var concepto = Assert.Single(c.Conceptos);
            Assert.Equal((0.887931m, 0.887931m, null, 0.887931m, 0.142069m), D(concepto));
            Assert.Equal((0.89m, 0.14m, 1.03m), (c.SubTotal, c.TotalImpuestosTrasladados, c.Total));
            Assert.Equal(0m, c.AjusteTotal);
        }
    }

    [Fact]
    public void BR_FIS_003_los_centavos_de_ven_de_la_decima_pieza_0_87_mas_0_16_no_pasan_el_validador()
    {
        // Lo que VEN guarda para la última devolución (DEC-132): la base 0.87 y el impuesto 0.16. El máximo para una base de 0.87 es 0.14.
        var concepto = new ConceptoFiscal("25171500", "P-1", 1m, "H87", "Pieza", "Refaccion de prueba", 0.87m, 0.87m, null, "02", [new TrasladoDeConcepto(Iva, "Tasa", 0.16m, 0.87m, 0.16m)]);

        var errores = ValidadorDeComprobante.ValidarConcepto(concepto, DecimalesEscritos.Individual);

        Assert.Contains(errores, e => e.Mensaje.Contains("límites", StringComparison.Ordinal));
    }

    [Fact]
    public void BR_CAT_006_con_precios_con_impuesto_el_descuento_de_ven_se_le_quita_el_impuesto()
    {
        // 1 × 116.00 con impuesto incluido y 10 %: VEN guarda descuento 11.60 (con el impuesto dentro), base 90 e impuesto 14.40; el CFDI lleva importe 100, descuento 10 y base 90.
        var r = ArmadorDeIngreso.Armar(Encabezado(), [Linea(1m, 90m, 11.6m, Tasa(Iva, 16m, 14.4m))], 104.4m, preciosConImpuesto: true, topeDeCentavos: 2);

        Assert.Null(r.Error);
        var c = r.Comprobante!;
        Assert.Equal((100m, 100m, 10m, 90m, 14.4m), D(c.Conceptos[0]));
        Assert.Equal((100m, 10m, 14.4m, 104.4m), (c.SubTotal, c.Descuento, c.TotalImpuestosTrasladados, c.Total));
    }

    [Fact]
    public void BR_CAT_006_sin_tope_configurado_lo_que_no_cuadra_no_se_ajusta_y_responde_BR_CAT_006()
    {
        var lineas = new[] { Linea(1m, 11.7325m, 0.6175m, Tasa(Iva, 16m, 1.8772m)), Linea(1m, 19.17m, 2.13m, Tasa(Iva, 16m, 3.0672m)) };

        var r = ArmadorDeIngreso.Armar(Encabezado(), lineas, 35.85m, preciosConImpuesto: false, topeDeCentavos: null);

        Assert.Null(r.Comprobante);
        Assert.Equal("BR-CAT-006", r.Error!.Codigo);
    }

    [Fact]
    public void BR_CAT_006_un_error_mayor_que_el_tope_no_se_ajusta()
    {
        var lineas = new[] { Linea(1m, 100m, 0m, Tasa(Iva, 16m, 16m)) };

        var r = ArmadorDeIngreso.Armar(Encabezado(), lineas, 116.03m, preciosConImpuesto: false, topeDeCentavos: 2);

        Assert.Equal("BR-CAT-006", r.Error!.Codigo);
    }

    [Fact]
    public void BR_CAT_006_si_ya_cuadra_no_se_toca_nada()
    {
        var r = ArmadorDeIngreso.Armar(Encabezado(), [Linea(1m, 100m, 0m, Tasa(Iva, 16m, 16m))], 116m, preciosConImpuesto: false, topeDeCentavos: 2);

        var c = r.Comprobante!;
        Assert.Equal(0m, c.AjusteTotal);
        Assert.Equal(0m, c.Conceptos[0].Ajuste);
        Assert.Equal((100m, 100m, null, 100m, 16m), D(c.Conceptos[0]));
    }

    [Fact]
    public void F19_una_linea_con_importe_en_cero_responde_fis_documento_linea_en_cero()
    {
        var r = ArmadorDeIngreso.Armar(Encabezado(), [Linea(1m, 0m, 10m)], 0m, preciosConImpuesto: false, topeDeCentavos: 2);

        Assert.Equal("fis.documento.linea_en_cero", r.Error!.Codigo);
    }

    [Fact]
    public void Un_texto_que_excede_el_maximo_es_un_error_y_no_se_recorta()
    {
        var larga = Linea(1m, 100m, 0m, Tasa(Iva, 16m, 16m)) with { Descripcion = new string('a', 1001) };

        var r = ArmadorDeIngreso.Armar(Encabezado(), [larga], 116m, preciosConImpuesto: false, topeDeCentavos: 2);

        Assert.Equal("fis.texto.no_valido", r.Error!.Codigo);
    }

    private static (decimal Vu, decimal Importe, decimal? Descuento, decimal Base, decimal? Impuesto) D(ConceptoFiscal c) =>
        (c.ValorUnitario, c.Importe, c.Descuento, c.Traslados[0].Base, c.Traslados[0].Importe);
}
