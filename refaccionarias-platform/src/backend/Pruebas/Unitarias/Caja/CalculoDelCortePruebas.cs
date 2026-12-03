using Plataforma.Caja.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Caja;

/// <summary>Efectivo esperado y diferencia (SPEC-POS-001 §5.1 y §6.4, AC-POS-02): reglas puras, con valores escritos a mano en cada prueba.</summary>
public sealed class CalculoDelCortePruebas
{
    private static readonly MovimientosDelTurno SinMovimientos = MovimientosDelTurno.Ninguno;

    [Fact]
    public void AC_POS_02_el_esperado_en_efectivo_suma_fondo_cobros_y_entradas_y_resta_cambio_devoluciones_salidas_y_retiros()
    {
        // 500 de fondo + (1000 recibidos − 120 de cambio) − 200 devueltos + 100 de entrada − 50 de salida − 150 de retiro = 1080
        var esperado = CalculoDelCorte.Esperado(
            500m, "efectivo", [new PagosDeForma("efectivo", 1000m, 120m), new PagosDeForma("efectivo", -200m, 0m)], new MovimientosDelTurno(100m, 50m, 150m));

        Assert.Equal(1080m, esperado["efectivo"]);
    }

    [Fact]
    public void AC_POS_02_otra_forma_de_pago_es_la_suma_de_sus_pagos_menos_sus_devoluciones_y_no_lleva_fondo()
    {
        var esperado = CalculoDelCorte.Esperado(500m, "efectivo", [new PagosDeForma("tarjeta", 300m, 0m), new PagosDeForma("tarjeta", -50m, 0m)], SinMovimientos);

        Assert.Equal(250m, esperado["tarjeta"]);
        Assert.Equal(500m, esperado["efectivo"]);
    }

    [Fact]
    public void AC_POS_02_sin_forma_de_efectivo_no_hay_efectivo_disponible()
    {
        Assert.Equal(0m, CalculoDelCorte.EfectivoEsperado(500m, null, [], SinMovimientos));
    }

    [Fact]
    public void AC_POS_02_la_diferencia_es_declarado_menos_esperado_y_lo_no_declarado_vale_cero()
    {
        var renglones = CalculoDelCorte.Renglones(
            new Dictionary<string, decimal> { ["efectivo"] = 100m, ["tarjeta"] = 40m },
            new Dictionary<string, decimal> { ["efectivo"] = 90m });

        Assert.Equal(-10m, renglones.Single(r => r.FormaPagoId == "efectivo").Diferencia);
        Assert.Equal(-40m, renglones.Single(r => r.FormaPagoId == "tarjeta").Diferencia);
    }

    [Fact]
    public void BR_POS_003_con_la_tolerancia_sin_definir_toda_diferencia_distinta_de_cero_esta_fuera()
    {
        var r = new[] { new RenglonDeCorte("efectivo", 100.01m, 100m, 0.01m) };

        Assert.Equal(0.01m, CalculoDelCorte.FueraDeTolerancia(r, null));
        Assert.Equal(0m, CalculoDelCorte.FueraDeTolerancia([new RenglonDeCorte("efectivo", 100m, 100m, 0m)], null));
    }

    [Fact]
    public void BR_POS_003_la_tolerancia_es_por_forma_de_pago_y_una_forma_fuera_basta_aunque_otra_compense()
    {
        var r = new[] { new RenglonDeCorte("efectivo", 90m, 100m, -10m), new RenglonDeCorte("tarjeta", 53m, 50m, 3m) };

        // Con tolerancia 5: efectivo (10) está fuera, tarjeta (3) no; la suma que se pide es solo la de las formas fuera.
        Assert.Equal(10m, CalculoDelCorte.FueraDeTolerancia(r, 5m));

        // El total con signo (−7) sería menor que la tolerancia, pero no es lo que se compara.
        Assert.Equal(-7m, r.Sum(x => x.Diferencia));
    }

    [Theory]
    [InlineData(1.00, true)]
    [InlineData(1.005, false)]
    [InlineData(0.001, false)]
    public void Los_importes_llevan_dos_decimales(double valor, bool valido) => Assert.Equal(valido, Validacion.TieneDosDecimales((decimal)valor));
}
