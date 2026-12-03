using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Validacion;
using Xunit;
using static Plataforma.Pruebas.Unitarias.Fiscal.DatosDePrueba;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// IT-063: el validador propio (SPEC-FIS-001 §6.1 punto 10). Cada regla citada falla con su caso escrito a mano; el validador no comparte funciones con el armado.
/// </summary>
public sealed class ValidadorDeComprobantePruebas
{
    private static ConceptoFiscal Concepto(decimal cantidad, decimal valorUnitario, decimal importe, decimal? descuento, decimal baseTraslado, decimal impuesto) =>
        new("25171500", "P-1", cantidad, "H87", "Pieza", "Refaccion de prueba", valorUnitario, importe, descuento, "02", [new TrasladoDeConcepto(Iva, "Tasa", 0.16m, baseTraslado, impuesto)]);

    private static ConceptoFiscal Valido() => Concepto(2m, 10m, 20m, null, 20m, 3.2m);

    [Fact]
    public void BR_CAT_006_un_concepto_correcto_pasa()
    {
        Assert.Empty(ValidadorDeComprobante.ValidarConcepto(Valido(), DecimalesEscritos.Individual));
    }

    [Theory]
    [InlineData(20.00002)]
    [InlineData(19.99998)]
    public void BR_CAT_006_el_importe_fuera_de_los_limites_de_cantidad_por_valor_unitario_falla(double importe)
    {
        var c = Concepto(2m, 10m, (decimal)importe, null, (decimal)importe, 3.2m);

        Assert.Contains(ValidadorDeComprobante.ValidarConcepto(c, DecimalesEscritos.Individual), e => e.Mensaje.Contains("de cantidad por valor unitario", StringComparison.Ordinal));
    }

    [Fact]
    public void BR_CAT_006_el_importe_dentro_de_la_tolerancia_de_medio_decimal_pasa()
    {
        // 79.052432 × 2.375 = 187.749526 exacto; el que sale de los cuadres puede diferir en millonésimas y sigue dentro de los límites del estándar.
        var c = Concepto(2.375m, 79.052432m, 187.749527m, null, 187.749527m, 30.039924m);

        Assert.Empty(ValidadorDeComprobante.ValidarConcepto(c, DecimalesEscritos.Individual));
    }

    [Fact]
    public void BR_CAT_006_el_impuesto_fuera_de_los_limites_de_base_por_tasa_falla()
    {
        var c = Concepto(1m, 0.87m, 0.87m, null, 0.87m, 0.16m);

        Assert.Contains(ValidadorDeComprobante.ValidarConcepto(c, DecimalesEscritos.Individual), e => e.Mensaje.Contains("base por tasa", StringComparison.Ordinal));
    }

    [Fact]
    public void BR_CAT_006_el_descuento_mayor_que_el_importe_o_negativo_falla()
    {
        Assert.NotEmpty(ValidadorDeComprobante.ValidarConcepto(Concepto(2m, 10m, 20m, 21m, 20m, 3.2m), DecimalesEscritos.Individual));
        Assert.NotEmpty(ValidadorDeComprobante.ValidarConcepto(Concepto(2m, 10m, 20m, -1m, 20m, 3.2m), DecimalesEscritos.Individual));
    }

    [Fact]
    public void BR_CAT_006_la_base_debe_ser_importe_menos_descuento()
    {
        var c = Concepto(2m, 10m, 20m, 2m, 20m, 3.2m);

        Assert.Contains(ValidadorDeComprobante.ValidarConcepto(c, DecimalesEscritos.Individual), e => e.Mensaje.Contains("importe − descuento", StringComparison.Ordinal));
    }

    [Fact]
    public void BR_CAT_006_valor_unitario_y_base_deben_ser_mayores_que_cero()
    {
        Assert.NotEmpty(ValidadorDeComprobante.ValidarConcepto(Concepto(1m, 0m, 0m, null, 0m, 0m), DecimalesEscritos.Individual));
        Assert.NotEmpty(ValidadorDeComprobante.ValidarConcepto(Concepto(1m, 5m, 5m, 5m, 0m, 0m), DecimalesEscritos.Individual));
    }

    [Fact]
    public void BR_CAT_006_un_descuento_con_mas_decimales_que_los_escritos_falla_en_la_global()
    {
        var c = Concepto(1m, 100m, 100m, 0.005m, 99.995m, 16m);

        Assert.Contains(ValidadorDeComprobante.ValidarConcepto(c, DecimalesEscritos.Global), e => e.Mensaje.Contains("decimales", StringComparison.Ordinal));
    }

    [Fact]
    public void BR_CAT_006_un_traslado_exento_no_lleva_tasa_ni_importe()
    {
        var c = new ConceptoFiscal("25171500", "P-1", 1m, "H87", "Pieza", "x", 10m, 10m, null, "02", [new TrasladoDeConcepto(Iva, "Exento", 0.16m, 10m, null)]);

        Assert.NotEmpty(ValidadorDeComprobante.ValidarConcepto(c, DecimalesEscritos.Individual));
    }

    [Fact]
    public void BR_CAT_006_los_totales_deben_ser_los_redondeos_una_sola_vez_y_el_total_el_de_la_venta()
    {
        var armado = ArmadorDeIngreso.Armar(Encabezado(), [Linea(1m, 100m, 0m, Tasa(Iva, 16m, 16m))], 116m, false, 2).Comprobante!;

        Assert.Empty(ValidadorDeComprobante.Validar(armado, 116m));
        Assert.Contains(ValidadorDeComprobante.Validar(armado, 116.01m), e => e.Mensaje.Contains("no es el de la venta", StringComparison.Ordinal));
        Assert.NotEmpty(ValidadorDeComprobante.Validar(armado with { SubTotal = 100.01m }, 116m));
        Assert.NotEmpty(ValidadorDeComprobante.Validar(armado with { Total = 116.01m }, 116.01m));
        Assert.NotEmpty(ValidadorDeComprobante.Validar(armado with { TotalImpuestosTrasladados = 15.99m }, 116m));
        Assert.NotEmpty(ValidadorDeComprobante.Validar(armado with { Traslados = [armado.Traslados[0] with { Importe = 15.99m }] }, 116m));
    }
}
