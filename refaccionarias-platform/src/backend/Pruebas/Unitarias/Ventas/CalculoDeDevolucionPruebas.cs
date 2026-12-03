using Plataforma.Ventas.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Ventas;

/// <summary>
/// Cuánto vale lo devuelto (SPEC-VEN-003 §5.1; BR-VEN-013; IT-050 criterio 3) y de dónde sale (criterio 4). Los esperados son literales hechos a mano, no salen del código que se prueba (L4).
/// </summary>
public sealed class CalculoDeDevolucionPruebas
{
    private static readonly ImpuestoDeLineaVendida[] Iva = [new("IVA16", 0m)];

    private static ParteDevuelta Devolver(decimal vendida, decimal antes, decimal q, decimal baseLinea, ImpuestoDeLineaVendida[] impuestos, YaDevueltoDeLinea? ya = null) =>
        CalculoDeDevolucion.DeLinea(vendida, antes, q, baseLinea, impuestos, ya ?? YaDevueltoDeLinea.Nada(impuestos.Length));

    private static YaDevueltoDeLinea Suma(params ParteDevuelta[] partes) =>
        new(partes.Sum(p => p.Importe), partes.Sum(p => p.Base), [.. Enumerable.Range(0, partes[0].Impuestos.Count).Select(i => partes.Sum(p => p.Impuestos[i]))]);

    [Fact]
    public void BR_VEN_013_Tres_piezas_con_iva_incluido_se_devuelven_de_una_en_una_y_la_ultima_cierra_al_centavo()
    {
        ImpuestoDeLineaVendida[] iva = [new("IVA16", 16m)];
        var primera = Devolver(3m, 0m, 1m, 100m, iva);
        Assert.Equal(38.67m, primera.Importe);
        Assert.Equal(33.33m, primera.Base);
        Assert.Equal(5.34m, primera.Impuestos[0]);

        var segunda = Devolver(3m, 1m, 1m, 100m, iva, Suma(primera));
        Assert.Equal(38.67m, segunda.Importe);

        var ultima = Devolver(3m, 2m, 1m, 100m, iva, Suma(primera, segunda));
        Assert.Equal(38.66m, ultima.Importe);
        Assert.Equal(33.34m, ultima.Base);
        Assert.Equal(5.32m, ultima.Impuestos[0]);
        Assert.Equal(116.00m, primera.Importe + segunda.Importe + ultima.Importe);
        Assert.Equal(16.00m, primera.Impuestos[0] + segunda.Impuestos[0] + ultima.Impuestos[0]);
    }

    [Fact]
    public void BR_VEN_013_Con_centavos_y_muchas_piezas_ninguna_parte_es_negativa_y_lo_devuelto_cierra_al_importe()
    {
        // 7 piezas de una línea de 0.05: cada una redondea a 0.01 y seis pasarían de lo cobrado; las partes se acotan a lo que resta y la última no sale negativa.
        var partes = new List<ParteDevuelta>();
        for (var i = 0; i < 7; i++)
        {
            partes.Add(Devolver(7m, i, 1m, 0.05m, [], partes.Count == 0 ? null : new YaDevueltoDeLinea(partes.Sum(p => p.Importe), partes.Sum(p => p.Base), [])));
        }

        Assert.Equal([0.01m, 0.01m, 0.01m, 0.01m, 0.01m, 0m, 0m], partes.Select(p => p.Importe));
        Assert.All(partes, p => Assert.True(p.Importe >= 0m && p.Base >= 0m));
        Assert.Equal(0.05m, partes.Sum(p => p.Importe));
    }

    [Fact]
    public void BR_VEN_013_Con_descuento_y_seis_decimales_la_segunda_mitad_es_el_resto_exacto()
    {
        // 2 piezas a 99.99 con 10 % de descuento e IVA incluido: cobrado 179.982 (base 155.156897 e IVA 24.825103 a seis decimales).
        ImpuestoDeLineaVendida[] iva = [new("IVA16", 24.825103m)];
        var mitad = Devolver(2m, 0m, 1m, 155.156897m, iva);
        Assert.Equal(89.99m, mitad.Importe);
        Assert.Equal(77.58m, mitad.Base);
        Assert.Equal(12.41m, mitad.Impuestos[0]);

        var resto = Devolver(2m, 1m, 1m, 155.156897m, iva, Suma(mitad));
        Assert.Equal(89.99m, resto.Importe);
        Assert.Equal(77.58m, resto.Base);
        Assert.Equal(12.41m, resto.Impuestos[0]);
        Assert.Equal(179.98m, mitad.Importe + resto.Importe);
    }

    [Fact]
    public void BR_VEN_013_Sin_impuestos_la_base_es_el_importe_y_el_centavo_va_a_la_ultima()
    {
        var primera = Devolver(3m, 0m, 1m, 10m, []);
        var segunda = Devolver(3m, 1m, 1m, 10m, [], new YaDevueltoDeLinea(primera.Importe, primera.Base, []));
        var ultima = Devolver(3m, 2m, 1m, 10m, [], new YaDevueltoDeLinea(primera.Importe + segunda.Importe, primera.Base + segunda.Base, []));
        Assert.Equal([3.33m, 3.33m, 3.34m], new[] { primera.Importe, segunda.Importe, ultima.Importe });
        Assert.All(new[] { primera, segunda, ultima }, p => Assert.Equal(p.Importe, p.Base));
    }

    [Fact]
    public void BR_VEN_013_Con_dos_impuestos_el_primero_absorbe_el_centavo_y_todo_cuadra()
    {
        // Base 100, IVA 16 e IEPS 8 sobre 4 piezas: cobrado 124. Una pieza vale 31.00 = 25.00 + 2.00 + 4.00.
        ImpuestoDeLineaVendida[] dos = [new("IVA16", 16m), new("IEPS8", 8m)];
        var una = Devolver(4m, 0m, 1m, 100m, dos);
        Assert.Equal(31.00m, una.Importe);
        Assert.Equal(25.00m, una.Base);
        Assert.Equal(2.00m, una.Impuestos[1]);
        Assert.Equal(4.00m, una.Impuestos[0]);
        Assert.Equal(una.Importe, una.Base + una.Impuestos.Sum());
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(1, 2, 2)]
    [InlineData(0, 0, 1)]
    public void BR_VEN_013_Una_cantidad_que_pasa_de_lo_vendido_o_no_positiva_es_un_error_de_programacion(double antes, double q, double vendida)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Devolver((decimal)vendida, (decimal)antes, (decimal)q, 10m, Iva));
    }

    [Theory]
    [InlineData(100, 30, 0, 70, 0, 0, 30, 0, 70, 0, 0)]
    [InlineData(50, 0, 60, 0, 0, 0, 0, 50, 0, 0, 0)]
    [InlineData(100, 0, 60, 40, 0, 0, 0, 60, 40, 0, 0)]
    [InlineData(100, 0, 0, 40, 25, 35, 0, 0, 40, 25, 35)]
    public void BR_VEN_010_El_reparto_baja_primero_el_adeudo_y_solo_lo_pagado_va_a_caja_o_saldo(
        double importe, double saldoPorPagar, double credito, double caja, double saldoFavor, double anticipos, double pend, double cred, double cajaEsperada, double sfaEsperado, double antEsperado)
    {
        var r = CalculoDeDevolucion.Repartir((decimal)importe, (decimal)saldoPorPagar, (decimal)credito, (decimal)caja, (decimal)saldoFavor, (decimal)anticipos);
        Assert.Equal([(decimal)pend, (decimal)cred, (decimal)cajaEsperada, (decimal)sfaEsperado, (decimal)antEsperado], [r.SaldoPendiente, r.Credito, r.Caja, r.SaldoFavorAplicado, r.Anticipos]);
        Assert.Equal((decimal)importe, r.Total);
    }

    [Fact]
    public void BR_VEN_010_Lo_que_no_cabe_en_lo_recibido_deja_el_total_corto_y_no_se_ajusta_en_silencio()
    {
        var r = CalculoDeDevolucion.Repartir(100m, 0m, 0m, 40m, 0m, 0m);
        Assert.Equal(40m, r.Total);
    }
}
