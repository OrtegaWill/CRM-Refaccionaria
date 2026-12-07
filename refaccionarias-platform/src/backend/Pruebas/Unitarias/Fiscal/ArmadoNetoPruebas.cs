using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Validacion;
using Xunit;
using Xunit.Abstractions;
using static Plataforma.Pruebas.Unitarias.Fiscal.DatosDePrueba;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// IT-424 (FX4, SPEC-FIS-002 §6.1.1): armado a precio neto con el volumen de SPEC-FIS-001 §6.1 punto 10 (ventas reales de VEN, semilla fija). El total es el de la venta o no se arma
/// (BR-CAT-006); la medición cuenta cuántas quedan sin solución con solo el paso 2 del ajuste. No hay umbral inventado: el resultado va al coordinador.
/// </summary>
public sealed class ArmadoNetoPruebas(ITestOutputHelper salida)
{
    private const int VentasPorCombinacion = 3_000;
    private static readonly int[] Topes = [1, 2];

    public static IEnumerable<object[]> Combinaciones() => GeneradorDeVentas.Combinaciones.Select(c => new object[] { c });

    [Theory]
    [MemberData(nameof(Combinaciones))]
    public void CP_FIS_132_y_133_el_armado_neto_cuadra_con_la_venta_o_falla_con_BR_CAT_006_y_se_cuentan_las_que_no_tienen_solucion(CombinacionDeVentas combinacion)
    {
        var azar = new Random(4240 + GeneradorDeVentas.Combinaciones.ToList().IndexOf(combinacion));
        var sinSolucion = new int[Topes.Length];
        for (var n = 0; n < VentasPorCombinacion; n++)
        {
            var venta = GeneradorDeVentas.Generar(azar, combinacion);
            for (var t = 0; t < Topes.Length; t++)
            {
                var otro = ArmadorDeIngreso.Armar(Encabezado(), venta.Lineas, venta.Total, venta.ConImpuestoIncluido, Topes[t], descuentoPorConcepto: false);
                if (otro.Error is not null)
                {
                    Assert.Equal(ArmadorDeIngreso.ErrorDeCuadre, otro.Error.Codigo);
                    sinSolucion[t]++;
                }
            }

            var r = ArmadorDeIngreso.Armar(Encabezado(), venta.Lineas, venta.Total, venta.ConImpuestoIncluido, Topes[^1], descuentoPorConcepto: false);
            if (r.Error is not null)
            {
                continue;
            }

            var c = r.Comprobante!;
            Assert.Equal(venta.Total, c.Total);
            Assert.Null(c.Descuento);
            Assert.All(c.Conceptos, k => Assert.Null(k.Descuento));
            Assert.All(c.Conceptos, k => Assert.Equal(k.Traslados.Count == 0 ? k.Importe : k.Traslados[0].Base, k.Importe));
            Assert.Empty(ValidadorDeComprobante.ValidarCuentas(c, venta.Total));
            Assert.True(c.Conceptos.Count(k => k.Ajuste != 0m) <= 1);
        }

        salida.WriteLine($"MEDICION FX4 {combinacion}: tope 1 centavo: {sinSolucion[0]}; tope 2 centavos: {sinSolucion[1]}; de {VentasPorCombinacion} sin solucion con solo el paso 2");
    }
}
