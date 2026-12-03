using Plataforma.Caja.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Caja;

/// <summary>A qué cobros se devuelve un importe: el primero cobrado, hasta lo que pagó (SPEC-VEN-003 §5.1, N5 y N6). Datos ficticios.</summary>
public sealed class RepartoDeReembolsosPruebas
{
    private static readonly DateTime Lunes = new(2026, 11, 2, 10, 0, 0, DateTimeKind.Utc);

    private static PagoReembolsable Pago(decimal reembolsable, int dias) => new(Guid.CreateVersion7(), reembolsable, Lunes.AddDays(dias));

    [Fact]
    public void AC_VEN003_se_devuelve_primero_al_cobro_mas_antiguo_hasta_lo_que_pago()
    {
        var reparto = RepartoDeReembolsos.Esperado([Pago(40m, 5), Pago(100m, 0)], 130m)!;

        Assert.Equal([(Lunes, 100m), (Lunes.AddDays(5), 30m)], reparto);
    }

    [Fact]
    public void AC_VEN003_los_pagos_de_un_mismo_cobro_se_suman_y_no_tienen_orden_entre_si()
    {
        var reparto = RepartoDeReembolsos.Esperado([Pago(60m, 0), Pago(40m, 0), Pago(50m, 3)], 90m)!;

        Assert.Equal([(Lunes, 90m)], reparto);
    }

    [Fact]
    public void AC_VEN003_lo_que_excede_lo_pagado_no_se_reparte()
    {
        Assert.Null(RepartoDeReembolsos.Esperado([Pago(40m, 0), Pago(10m, 1)], 50.01m));
    }

    [Fact]
    public void AC_VEN003_un_pago_ya_reembolsado_por_completo_no_aparece_y_un_importe_cero_no_reparte_nada()
    {
        var reparto = RepartoDeReembolsos.Esperado([Pago(0m, 0), Pago(-5m, 1), Pago(30m, 2)], 20m)!;

        Assert.Equal([(Lunes.AddDays(2), 20m)], reparto);
        Assert.Empty(RepartoDeReembolsos.Esperado([Pago(30m, 0)], 0m)!);
    }
}
