using Plataforma.Caja.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Caja;

/// <summary>El cambio solo sale del efectivo y una referencia que parece número de tarjeta se rechaza (SPEC-POS-001 §5.1, T6). Datos ficticios.</summary>
public sealed class RepartoDePagosPruebas
{
    private static PagoPorCobrar Pago(string forma, decimal importe, bool efectivo) => new(Guid.CreateVersion7(), forma, importe, null, efectivo);

    [Fact]
    public void El_cambio_se_asigna_solo_al_renglon_de_efectivo()
    {
        var reparto = RepartoDePagos.Repartir([Pago("tarjeta", 80m, false), Pago("efectivo", 30m, true)], 10m)!;

        Assert.Equal([0m, 10m], reparto.Select(r => r.Cambio));
        Assert.Equal([80m, 20m], reparto.Select(r => r.Aplicado));
    }

    [Fact]
    public void Un_cambio_mayor_al_efectivo_recibido_no_se_reparte()
    {
        Assert.Null(RepartoDePagos.Repartir([Pago("tarjeta", 120m, false)], 20m));
        Assert.Null(RepartoDePagos.Repartir([Pago("tarjeta", 70m, false), Pago("efectivo", 50m, true)], 51m));
        Assert.Null(RepartoDePagos.Repartir([Pago("efectivo", 10m, true)], -1m));
    }

    [Fact]
    public void El_cambio_de_lo_entregado_de_mas_es_la_diferencia_contra_lo_aplicable()
    {
        Assert.Equal(60m, RepartoDePagos.CambioDe([Pago("efectivo", 100m, true)], 40m));
        Assert.Equal(0m, RepartoDePagos.CambioDe([Pago("efectivo", 30m, true)], 40m));
    }

    [Theory]
    [InlineData("4111111111111111", true)]
    [InlineData("4111 1111 1111 1111", true)]
    [InlineData("4111-1111-1111-1111", true)]
    [InlineData("4111111111111112", false)]
    [InlineData("APR-001", false)]
    [InlineData("123456789012", false)]
    [InlineData(null, false)]
    [InlineData("AUT 4111111111111111", true)]
    [InlineData("4111.1111.1111.1111", true)]
    [InlineData("tarjeta 4111/1111/1111/1111 ok", true)]
    [InlineData("AUT-884412", false)]
    [InlineData("AUT 123456 FOLIO 98765", false)]
    [InlineData("20261202 1234567890 12345", false)]
    [InlineData("40000000000000000000000", false)]
    public void Una_referencia_de_13_a_19_digitos_que_pasa_Luhn_parece_numero_de_tarjeta(string? referencia, bool esperado) =>
        Assert.Equal(esperado, RepartoDePagos.PareceNumeroDeTarjeta(referencia));
}
