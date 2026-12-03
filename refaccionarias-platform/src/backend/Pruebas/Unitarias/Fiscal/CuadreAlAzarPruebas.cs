using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Validacion;
using Plataforma.Ventas.Dominio;
using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;
using static Plataforma.Pruebas.Unitarias.Fiscal.DatosDePrueba;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// IT-063 criterio 2 (SPEC-FIS-001 §6.1 punto 18): 10,000 ventas al azar por combinación, calculadas con la calculadora real de VEN, con sus devoluciones parciales y su global:
/// total igual al de VEN, ajuste dentro del tope y validador en verde. Semilla fija: la simulación es repetible.
/// </summary>
public sealed class CuadreAlAzarPruebas(ITestOutputHelper salida)
{
    private const int VentasPorCombinacion = 10_000;
    private const int Tope = 2;
    private const int MuestraDeEsquema = 500;
    private const int ExcluidasMaximas = 10;
    private static readonly TimeSpan Plazo = TimeSpan.FromSeconds(100);

    public static IEnumerable<object[]> Combinaciones() => GeneradorDeVentas.Combinaciones.Select(c => new object[] { c });

    [Theory]
    [MemberData(nameof(Combinaciones))]
    public void BR_CAT_006_10000_ventas_cuadran_al_centavo_con_ajuste_dentro_del_tope(CombinacionDeVentas combinacion)
    {
        var azar = new Random(Semilla(combinacion));
        var reloj = Stopwatch.StartNew();
        var sinAjuste = 0;
        var conAjuste = 0;
        var mayor = 0m;
        for (var n = 0; n < VentasPorCombinacion; n++)
        {
            Assert.True(reloj.Elapsed < Plazo, "La simulación excedió su plazo.");
            var venta = GeneradorDeVentas.Generar(azar, combinacion);
            var r = ArmadorDeIngreso.Armar(Encabezado(), venta.Lineas, venta.Total, venta.ConImpuestoIncluido, Tope);

            Assert.True(r.Error is null, $"{combinacion} venta {n}: {r.Error?.Mensaje}");
            var c = r.Comprobante!;
            Assert.Equal(venta.Total, c.Total);
            Assert.True(Math.Abs(c.AjusteTotal) <= 0.02m);
            Assert.Empty(ValidadorDeComprobante.ValidarCuentas(c, venta.Total));
            var movido = c.Conceptos.Count(k => k.Ajuste != 0m);
            Assert.True(movido <= 1);
            foreach (var k in c.Conceptos)
            {
                mayor = Math.Max(mayor, Math.Abs(k.Ajuste));
            }

            if (n % MuestraDeEsquema == 0)
            {
                Assert.Empty(ValidadorDeEsquema.Validar(c));
            }

            if (c.AjusteTotal == 0m)
            {
                sinAjuste++;
            }
            else
            {
                conAjuste++;
            }
        }

        Assert.True(mayor <= 0.02m);
        salida.WriteLine($"{combinacion}: sin ajuste {sinAjuste}, con ajuste {conAjuste}, mayor movimiento {mayor}");
    }

    [Theory]
    [MemberData(nameof(Combinaciones))]
    public void BR_FIS_003_las_devoluciones_parciales_de_una_venta_suman_el_total_y_pasan_el_validador(CombinacionDeVentas combinacion)
    {
        var azar = new Random(Semilla(combinacion) + 1);
        var egresos = 0;
        var reloj = Stopwatch.StartNew();
        for (var n = 0; n < VentasPorCombinacion; n++)
        {
            Assert.True(reloj.Elapsed < Plazo, "La simulación excedió su plazo.");
            var venta = GeneradorDeVentas.Generar(azar, combinacion);
            var yaDevuelto = venta.Calculo.Lineas.Select(l => (Cantidad: 0m, Importe: 0m, Base: 0m, Impuestos: new decimal[l.Impuestos.Count])).ToArray();
            for (var devolucion = 0; devolucion < 3; devolucion++)
            {
                var partes = new List<LineaParaNotaDeCredito>();
                for (var i = 0; i < venta.Calculo.Lineas.Count; i++)
                {
                    var l = venta.Calculo.Lineas[i];
                    var resta = l.Cantidad - yaDevuelto[i].Cantidad;
                    if (resta <= 0 || azar.Next(3) != 0)
                    {
                        continue;
                    }

                    var cantidad = devolucion == 2 || azar.Next(2) == 0 ? resta : Math.Max(0.001m, Math.Round(resta * azar.Next(1, 100) / 100m, 3));
                    var ya = new YaDevueltoDeLinea(yaDevuelto[i].Importe, yaDevuelto[i].Base, yaDevuelto[i].Impuestos);
                    var parte = CalculoDeDevolucion.DeLinea(
                        l.Cantidad, yaDevuelto[i].Cantidad, cantidad, l.Base, [.. l.Impuestos.Select(x => new ImpuestoDeLineaVendida(x.Clave, x.Monto))], ya);
                    yaDevuelto[i] = (yaDevuelto[i].Cantidad + cantidad, yaDevuelto[i].Importe + parte.Importe, yaDevuelto[i].Base + parte.Base,
                        [.. yaDevuelto[i].Impuestos.Select((m, k) => m + parte.Impuestos[k])]);
                    partes.Add(Devuelta(cantidad, parte.Importe, [.. venta.Lineas[i].Impuestos]));
                }

                var total = partes.Sum(p => p.Importe);
                if (total == 0m)
                {
                    continue;
                }

                var r = ArmadorDeEgreso.Armar(Encabezado("E"), partes, total, Tope);

                Assert.True(r.Error is null, $"{combinacion} venta {n} devolución {devolucion}: {r.Error?.Mensaje}");
                Assert.Equal(total, r.Comprobante!.Total);
                Assert.Empty(ValidadorDeComprobante.ValidarCuentas(r.Comprobante, total));
                Assert.True(Math.Abs(r.Comprobante.AjusteTotal) <= 0.02m);
                egresos++;
            }
        }

        salida.WriteLine($"{combinacion}: {egresos} egresos");
    }

    [Theory]
    [MemberData(nameof(Combinaciones))]
    public void BR_FIS_001_la_global_de_varias_ventas_suma_sus_totales_y_lo_demas_se_excluye_con_motivo(CombinacionDeVentas combinacion)
    {
        var azar = new Random(Semilla(combinacion) + 2);
        var incluidas = 0;
        var excluidas = 0;
        var reloj = Stopwatch.StartNew();
        for (var n = 0; n < VentasPorCombinacion / 100; n++)
        {
            Assert.True(reloj.Elapsed < Plazo, "La simulación excedió su plazo.");
            var ventas = new List<VentaParaGlobal>();
            for (var v = 0; v < 100; v++)
            {
                var venta = GeneradorDeVentas.Generar(azar, combinacion);
                ventas.Add(new VentaParaGlobal($"F{n}-{v}", venta.Calculo.Totales.Subtotal, venta.Calculo.Totales.Impuestos, venta.Total, Grupos(venta)));
            }

            var encabezado = Encabezado(global: new InformacionGlobal("04", "12", "2026")) with { Folio = "G" + n };
            var r = ArmadorDeGlobal.Armar(encabezado, ventas);

            Assert.Equal(ventas.Count, (r.Comprobante?.Conceptos.Count ?? 0) + r.Excluidas.Count);
            Assert.All(r.Excluidas, e => Assert.False(string.IsNullOrWhiteSpace(e.Motivo)));
            if (r.Comprobante is { } c)
            {
                var folios = c.Conceptos.Select(k => k.NoIdentificacion).ToHashSet();
                var total = ventas.Where(x => folios.Contains(x.Folio)).Sum(x => x.Total);
                Assert.Equal(total, c.Total);
                Assert.Empty(ValidadorDeComprobante.ValidarCuentas(c, total));
                incluidas += c.Conceptos.Count;
            }

            excluidas += r.Excluidas.Count;
        }

        salida.WriteLine($"{combinacion}: {incluidas} incluidas, {excluidas} excluidas");
        Assert.Equal(VentasPorCombinacion, incluidas + excluidas);

        // Solo se excluyen ventas de unos centavos que no pasan el validador (punto 10).
        Assert.True(excluidas <= ExcluidasMaximas, $"{combinacion}: {excluidas} ventas excluidas de {VentasPorCombinacion}.");
    }

    [Fact]
    public void BR_CAT_006_con_tope_de_un_centavo_nunca_se_ajusta_mas_de_un_centavo_ni_se_mueve_un_concepto_mas_de_un_centavo()
    {
        var azar = new Random(77);
        var rechazadas = 0;
        foreach (var combinacion in GeneradorDeVentas.Combinaciones)
        {
            for (var n = 0; n < 400; n++)
            {
                var venta = GeneradorDeVentas.Generar(azar, combinacion);
                var r = ArmadorDeIngreso.Armar(Encabezado(), venta.Lineas, venta.Total, venta.ConImpuestoIncluido, 1);
                if (r.Error is not null)
                {
                    rechazadas++;
                    Assert.Equal("BR-CAT-006", r.Error.Codigo);
                    continue;
                }

                Assert.True(Math.Abs(r.Comprobante!.AjusteTotal) <= 0.01m, $"{combinacion} venta {n}: ajuste {r.Comprobante.AjusteTotal}");
                Assert.All(r.Comprobante.Conceptos, k => Assert.True(Math.Abs(k.Ajuste) <= 0.01m, $"{combinacion} venta {n}: movimiento {k.Ajuste}"));
            }
        }

        salida.WriteLine($"Con tope de un centavo se rechazaron {rechazadas} de {GeneradorDeVentas.Combinaciones.Count * 400}.");
        Assert.True(rechazadas > 0);
    }

    internal static List<GrupoDeVenta> Grupos(VentaAlAzar venta)
    {
        var grupos = new Dictionary<(string, string, decimal), (decimal Base, decimal Monto)>();
        foreach (var l in venta.Lineas)
        {
            foreach (var i in l.Impuestos)
            {
                var clave = (i.Impuesto, i.TipoFactor, i.Tasa);
                grupos.TryGetValue(clave, out var actual);
                grupos[clave] = (actual.Base + l.Base, actual.Monto + i.Monto);
            }
        }

        return [.. grupos.Select(g => new GrupoDeVenta(g.Key.Item1, g.Key.Item2, g.Key.Item3, g.Value.Base, g.Value.Monto))];
    }

    private static int Semilla(CombinacionDeVentas c) => 1000 + GeneradorDeVentas.Combinaciones.ToList().IndexOf(c);
}
