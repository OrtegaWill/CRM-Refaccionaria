using Plataforma.Compartido;
using Plataforma.Inventarios.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Inventarios;

/// <summary>Reglas puras de INV (SPEC-INV-001 §11): costo promedio con existencia cero y negativa, disponible y faltante, tipos de movimiento y validación.</summary>
public sealed class ReglasDeInventarioPruebas
{
    [Fact]
    public void BR_INV_008_el_promedio_pondera_la_existencia_previa_con_la_entrada()
    {
        // (10 × 5.00 + 10 × 7.00) ÷ 20 = 6.00
        Assert.Equal(6m, CostoPromedio.DespuesDeEntrada(10m, 5m, 10m, 7m));

        // (3 × 10.3333 + 7 × 12.5) ÷ 10 = 11.84999 → 11.8500
        Assert.Equal(11.85m, CostoPromedio.DespuesDeEntrada(3m, 10.3333m, 7m, 12.5m));
    }

    [Theory]
    [InlineData(0, 5, 3, 9)]
    [InlineData(-4, 5, 3, 9)]
    public void BR_INV_008_con_existencia_en_cero_o_negativa_el_promedio_pasa_a_ser_el_de_la_entrada(int existencia, int previo, int cantidad, int costo)
    {
        Assert.Equal(costo, CostoPromedio.DespuesDeEntrada(existencia, previo, cantidad, costo));
    }

    [Fact]
    public void BR_INV_008_sin_costo_previo_el_promedio_es_el_de_la_entrada()
    {
        Assert.Equal(4.5m, CostoPromedio.DespuesDeEntrada(10m, null, 2m, 4.5m));
    }

    [Fact]
    public void BR_INV_008_el_promedio_se_redondea_a_cuatro_decimales_con_la_mitad_hacia_afuera()
    {
        // (1 × 1.0000 + 1 × 1.0001) ÷ 2 = 1.00005 → 1.0001
        Assert.Equal(1.0001m, CostoPromedio.DespuesDeEntrada(1m, 1m, 1m, 1.0001m));
    }

    [Theory]
    [InlineData(10, 4, 6)]
    [InlineData(10, 10, 0)]
    [InlineData(3, 5, -2)]
    public void BR_INV_004_el_disponible_es_existencia_menos_reservado(int existencia, int reservado, int esperado)
    {
        Assert.Equal(esperado, Saldos.Disponible(existencia, reservado));
    }

    [Theory]
    [InlineData(5, 5, 0)]
    [InlineData(5, 3, 2)]
    [InlineData(5, 0, 5)]
    [InlineData(5, -2, 5)]
    public void BR_INV_006_el_faltante_es_lo_que_no_alcanza_y_un_disponible_negativo_cuenta_como_cero(int cantidad, int disponible, int faltante)
    {
        Assert.Equal(faltante, Saldos.Faltante(cantidad, disponible));
    }

    [Theory]
    [InlineData("entrada_compra", 1)]
    [InlineData("salida_venta", -1)]
    [InlineData("entrada_ajuste", 1)]
    [InlineData("salida_ajuste", -1)]
    [InlineData("salida_merma", -1)]
    public void Los_tipos_de_movimiento_tienen_su_sentido(string tipo, int sentido)
    {
        Assert.Equal(sentido, TiposDeMovimiento.SentidoDe(tipo));
    }

    [Fact]
    public void El_ajuste_de_conteo_no_tiene_sentido_fijo_y_los_tipos_inventados_no_existen()
    {
        Assert.Null(TiposDeMovimiento.SentidoDe("ajuste_conteo"));
        Assert.True(TiposDeMovimiento.Existe("ajuste_conteo"));
        Assert.False(TiposDeMovimiento.Existe("salida_regalo"));
        Assert.Equal(["entrada_ajuste", "salida_ajuste", "salida_merma"], TiposDeMovimiento.Manuales.Order().ToArray());
    }

    [Fact]
    public void La_cantidad_es_positiva_con_cuatro_decimales_como_maximo()
    {
        var errores = new List<DetalleError>();
        _ = Validacion.CantidadPositiva("cantidad", 0m, errores);
        _ = Validacion.CantidadPositiva("cantidad", 1.00001m, errores);
        _ = Validacion.CantidadPositiva("cantidad", null, errores);
        _ = Validacion.CantidadPositiva("cantidad", 1.5m, errores);
        Assert.Equal(3, errores.Count);
    }

    [Fact]
    public void El_costo_no_puede_ser_negativo_ni_llevar_mas_de_cuatro_decimales()
    {
        var errores = new List<DetalleError>();
        _ = Validacion.Costo("costoUnitario", -0.0001m, errores);
        _ = Validacion.Costo("costoUnitario", 1.23456m, errores);
        _ = Validacion.Costo("costoUnitario", 1.2345m, errores);
        _ = Validacion.Costo("costoUnitario", 0m, errores);
        Assert.Equal(2, errores.Count);
    }
}
