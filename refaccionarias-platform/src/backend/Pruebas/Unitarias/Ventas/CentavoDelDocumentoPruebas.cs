using Plataforma.Ventas.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Ventas;

/// <summary>
/// El centavo del documento en devoluciones (SPEC-VEN-003 §5.1, DEC-179; BR-VEN-013; IT-069). Los esperados son literales hechos a mano (L4). Datos ficticios.
/// </summary>
public sealed class CentavoDelDocumentoPruebas
{
    private static ParteDevuelta P(decimal importe, decimal baseParte, params decimal[] impuestos) => new(importe, baseParte, impuestos);

    private static void Igual(ParteDevuelta esperada, ParteDevuelta real)
    {
        Assert.Equal(esperada.Importe, real.Importe);
        Assert.Equal(esperada.Base, real.Base);
        Assert.Equal(esperada.Impuestos, real.Impuestos);
    }

    [Fact]
    public void BR_VEN_013_La_devolucion_que_agota_con_diferencia_positiva_la_carga_al_primer_impuesto_de_la_ultima_linea()
    {
        var r = CalculoDeDevolucion.AjustarAlDocumento([P(0.05m, 0.04m, 0.01m), P(0.05m, 0.04m, 0.01m)], 0.11m, agota: true);

        Igual(P(0.05m, 0.04m, 0.01m), r[0]);
        Igual(P(0.06m, 0.04m, 0.02m), r[1]);
    }

    [Fact]
    public void BR_VEN_013_Sin_impuestos_la_diferencia_positiva_va_a_la_base()
    {
        var r = CalculoDeDevolucion.AjustarAlDocumento([P(0.05m, 0.05m)], 0.06m, agota: true);

        Igual(P(0.06m, 0.06m), r[0]);
    }

    [Fact]
    public void BR_VEN_013_La_diferencia_negativa_se_resta_de_la_ultima_hacia_atras_sin_bajar_de_cero()
    {
        // Cinco de 0.0464 y una de 0.0116 (total 0.24); a centavos suman 0.26. Cargar -0.02 a la última la dejaría en -0.01.
        ParteDevuelta[] partes = [P(0.05m, 0.04m, 0.01m), P(0.05m, 0.04m, 0.01m), P(0.05m, 0.04m, 0.01m), P(0.05m, 0.04m, 0.01m), P(0.05m, 0.04m, 0.01m), P(0.01m, 0.01m, 0.00m)];

        var r = CalculoDeDevolucion.AjustarAlDocumento(partes, 0.24m, agota: true);

        Igual(P(0.05m, 0.04m, 0.01m), r[3]);
        Igual(P(0.04m, 0.04m, 0.00m), r[4]);
        Igual(P(0.00m, 0.00m, 0.00m), r[5]);
        Assert.Equal(0.24m, r.Sum(x => x.Importe));
    }

    [Fact]
    public void BR_VEN_013_Dentro_de_la_linea_se_resta_primero_de_los_impuestos_en_orden_y_despues_de_la_base()
    {
        var soloImpuestos = CalculoDeDevolucion.AjustarAlDocumento([P(0.10m, 0.05m, 0.02m, 0.03m)], 0.06m, agota: false);
        Igual(P(0.06m, 0.05m, 0.00m, 0.01m), soloImpuestos[0]);

        var tambienBase = CalculoDeDevolucion.AjustarAlDocumento([P(0.10m, 0.05m, 0.02m, 0.03m)], 0.02m, agota: false);
        Igual(P(0.02m, 0.02m, 0.00m, 0.00m), tambienBase[0]);
    }

    [Fact]
    public void BR_VEN_013_Una_devolucion_parcial_nunca_pasa_de_lo_que_falta_y_puede_valer_cero()
    {
        var cero = CalculoDeDevolucion.AjustarAlDocumento([P(0.05m, 0.04m, 0.01m)], 0.00m, agota: false);
        Igual(P(0.00m, 0.00m, 0.00m), cero[0]);

        // Por debajo de lo que falta y sin agotar: no se toca.
        var sinCambio = CalculoDeDevolucion.AjustarAlDocumento([P(0.05m, 0.04m, 0.01m)], 0.30m, agota: false);
        Igual(P(0.05m, 0.04m, 0.01m), sinCambio[0]);
    }

    [Fact]
    public void BR_VEN_013_La_ultima_pieza_de_una_linea_no_deja_el_impuesto_negativo()
    {
        // Línea de 5 × 0.0464 (base 0.20, IVA 0.032; cobrado 0.23): cuatro piezas de 0.05 dejan 0.03 para la quinta, con base 0.04 por resto. Antes, IVA -0.01.
        ImpuestoDeLineaVendida[] iva = [new("IVA16", 0.032m)];
        var ya = new YaDevueltoDeLinea(0.20m, 0.16m, [0.04m]);

        var ultima = CalculoDeDevolucion.DeLinea(5m, 4m, 1m, 0.20m, iva, ya);

        Igual(P(0.03m, 0.03m, 0.00m), ultima);
    }
}
