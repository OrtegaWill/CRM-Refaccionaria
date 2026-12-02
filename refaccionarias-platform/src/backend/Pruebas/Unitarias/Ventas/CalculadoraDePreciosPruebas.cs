using Plataforma.Core.Contratos;
using Plataforma.Ventas.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Ventas;

/// <summary>
/// IT-040 criterios 1 y 2: la calculadora de precios, descuentos e impuestos (SPEC-VEN-001 §5 y §6.1; DEC-142; BR-VEN-004 a 006; BR-CAT-006 y 007),
/// contra un cálculo independiente con fracciones exactas. Los literales son propios (L4): nada se lee del código que se prueba.
/// </summary>
public sealed class CalculadoraDePreciosPruebas
{
    private static readonly ImpuestoAplicable Iva = new("IVA16", "IVA 16 %", 16m);
    private static readonly ImpuestoAplicable Otro = new("IEPS8", "Impuesto especial 8 %", 8m);
    private static readonly LimitesDeQuienVende SinLimite = new(100m, 100m);

    private static LineaPorCalcular Linea(
        decimal cantidad, decimal lista, decimal? manual = null, decimal? descuentoManual = null, DescuentoCandidato[]? candidatos = null, ImpuestoAplicable[]? impuestos = null,
        decimal? costo = null, decimal? margen = null) =>
        new(cantidad, lista, manual, descuentoManual, candidatos ?? [], impuestos ?? [Iva], costo, margen);

    // ---------- criterio 1: redondeo ----------

    [Fact]
    public void DEC_142_caso_desglosado_el_impuesto_se_suma_a_la_base_y_el_total_va_a_centavos()
    {
        var r = CalculadoraDePrecios.Calcular([Linea(3m, 100m, candidatos: [new("promocion", 12m)])], preciosConImpuesto: false, SinLimite);

        var l = Assert.Single(r.Lineas);
        Assert.Equal(300m, l.ImporteBruto);
        Assert.Equal(264m, l.Importe);
        Assert.Equal(36m, l.Descuento.Monto);
        Assert.Equal("promocion", l.Descuento.Tipo);
        Assert.Equal(264m, l.Base);
        Assert.Equal(42.24m, Assert.Single(l.Impuestos).Monto);
        Assert.Equal(306.24m, l.Total);
        Assert.Equal(88m, l.PrecioAplicado);
        Assert.Equal((264m, 36m, 42.24m, 306.24m), (r.Totales.Subtotal, r.Totales.DescuentoTotal, r.Totales.Impuestos, r.Totales.Total));
    }

    [Fact]
    public void DEC_142_caso_incluido_la_linea_conserva_sus_decimales_y_solo_el_documento_va_a_centavos()
    {
        var r = CalculadoraDePrecios.Calcular([Linea(3m, 19.99m, candidatos: [new("cliente", 8m)])], preciosConImpuesto: true, SinLimite);

        var l = Assert.Single(r.Lineas);
        Assert.Equal(59.97m, l.ImporteBruto);
        Assert.Equal(55.1724m, l.Importe); // 3 × 19.99 × 0.92, sin llevarlo a 55.17
        Assert.Equal(4.7976m, l.Descuento.Monto);
        Assert.Equal(47.562414m, l.Base); // 55.1724 ÷ 1.16
        Assert.Equal(7.609986m, Assert.Single(l.Impuestos).Monto);
        Assert.Equal(l.Importe, l.Base + l.Impuestos.Sum(i => i.Monto));
        Assert.Equal(18.3908m, l.PrecioAplicado);
        Assert.Equal((47.56m, 4.80m, 7.61m, 55.17m), (r.Totales.Subtotal, r.Totales.DescuentoTotal, r.Totales.Impuestos, r.Totales.Total));
    }

    [Fact]
    public void DEC_142_nada_se_redondea_por_linea_diez_lineas_de_diez_centavos_con_impuesto_incluido()
    {
        var r = CalculadoraDePrecios.Calcular([.. Enumerable.Range(0, 10).Select(_ => Linea(1m, 0.10m))], preciosConImpuesto: true, SinLimite);

        // Por línea: 0.10 ÷ 1.16 = 0.086207 de base y 0.013793 de impuesto. Redondear cada línea a centavos daría 0.09 y 0.01, y un documento de 0.90 y 0.10: prohibido por DEC-142.
        Assert.All(r.Lineas, l => Assert.Equal((0.086207m, 0.013793m, 0.10m), (l.Base, l.Impuestos[0].Monto, l.Total)));
        Assert.Equal((0.86m, 0.14m, 1.00m), (r.Totales.Subtotal, r.Totales.Impuestos, r.Totales.Total));
    }

    [Fact]
    public void DEC_142_el_total_es_la_suma_exacta_y_no_la_suma_de_centavos_por_linea()
    {
        // Tres líneas de 0.335: cada una a centavos daría 0.34 (1.02 en total); la suma exacta es 1.005, que a centavos es 1.01.
        var incluido = CalculadoraDePrecios.Calcular([.. Enumerable.Range(0, 3).Select(_ => Linea(1m, 0.335m, impuestos: []))], preciosConImpuesto: true, SinLimite);
        Assert.Equal(1.01m, incluido.Totales.Total);

        // Desglosado: 7 líneas de 1.03 con 16 %: el impuesto exacto es 7 × 0.1648 = 1.1536; por línea a centavos serían 7 × 0.16 = 1.12.
        var desglosado = CalculadoraDePrecios.Calcular([.. Enumerable.Range(0, 7).Select(_ => Linea(1m, 1.03m))], preciosConImpuesto: false, SinLimite);
        Assert.Equal((7.21m, 1.15m, 8.36m), (desglosado.Totales.Subtotal, desglosado.Totales.Impuestos, desglosado.Totales.Total));
    }

    [Fact]
    public void BR_CAT_007_exentos_y_varias_tasas_con_y_sin_impuesto_incluido()
    {
        var exenta = CalculadoraDePrecios.CalcularLinea(Linea(2m, 50m, impuestos: []), true, SinLimite);
        Assert.Empty(exenta.Impuestos);
        Assert.Equal((100m, 100m, 100m), (exenta.Base, exenta.Importe, exenta.Total));

        // Dos tasas (16 y 8) con impuesto incluido: base = 124 ÷ 1.24 = 100; cada impuesto lleva su parte y los tres suman el importe.
        var dos = CalculadoraDePrecios.CalcularLinea(Linea(1m, 124m, impuestos: [Iva, Otro]), true, SinLimite);
        Assert.Equal(100m, dos.Base);
        Assert.Equal([16m, 8m], dos.Impuestos.Select(i => i.Monto));
        Assert.Equal(124m, dos.Total);

        // El sobrante de los seis decimales va en el primer impuesto: 10 ÷ 1.24 = 8.064516; 8 % es 0.645161; el primero toma 10 − 8.064516 − 0.645161.
        var sobrante = CalculadoraDePrecios.CalcularLinea(Linea(1m, 10m, impuestos: [Iva, Otro]), true, SinLimite);
        Assert.Equal(8.064516m, sobrante.Base);
        Assert.Equal([1.290323m, 0.645161m], sobrante.Impuestos.Select(i => i.Monto));
        Assert.Equal(10m, sobrante.Base + sobrante.Impuestos.Sum(i => i.Monto));

        var desglosado = CalculadoraDePrecios.CalcularLinea(Linea(1m, 100m, impuestos: [Iva, Otro]), false, SinLimite);
        Assert.Equal((100m, 124m), (desglosado.Base, desglosado.Total));
        Assert.Equal([16m, 8m], desglosado.Impuestos.Select(i => i.Monto));
    }

    [Fact]
    public void DEC_142_mil_ventas_al_azar_coinciden_con_el_calculo_independiente_de_fracciones_exactas()
    {
        var azar = new Random(20261202);
        decimal[][] juegosDeTasas = [[], [16m], [16m, 8m], [0m], [8m, 16m, 3.5m], [16.0000m, 0.5125m]];
        for (var caso = 0; caso < 1000; caso++)
        {
            var incluido = azar.Next(2) == 0;
            var realista = caso % 2 == 0;
            var lineas = new List<LineaPorCalcular>();
            var independientes = new List<LineaIndependiente>();
            var cuantas = azar.Next(1, 13);
            for (var i = 0; i < cuantas; i++)
            {
                // Mitad de los casos con datos de mostrador (piezas enteras, precios a centavos, descuentos enteros); la otra mitad, con los cuatro decimales que admite el modelo.
                var cantidad = realista ? azar.Next(1, 40) : azar.Next(1, 5_000_000) / 10_000m;
                var precio = realista ? azar.Next(1, 500_000) / 100m : azar.Next(1, 90_000_000) / 10_000m;
                var descuento = azar.Next(3) == 0 ? 0m : realista ? azar.Next(1, 60) : azar.Next(1, 1_000_000) / 10_000m;
                var tasas = realista ? juegosDeTasas[azar.Next(3)] : juegosDeTasas[azar.Next(juegosDeTasas.Length)];
                lineas.Add(Linea(cantidad, precio, candidatos: descuento > 0 ? [new("promocion", descuento)] : [], impuestos: [.. tasas.Select((t, n) => new ImpuestoAplicable("T" + n, "Tasa " + n, t))]));
                independientes.Add(new LineaIndependiente(cantidad, precio, descuento, tasas));
            }

            var r = CalculadoraDePrecios.Calcular(lineas, incluido, SinLimite);
            var esperado = VentaIndependiente.Calcular(independientes, incluido);

            Assert.Equal(esperado.Importes, r.Lineas.Select(l => l.Importe));
            Assert.Equal(esperado.Bases, r.Lineas.Select(l => l.Base));
            Assert.Equal(esperado.ImpuestosPorLinea, r.Lineas.Select(l => l.Impuestos.Sum(i => i.Monto)));
            Assert.Equal((esperado.Subtotal, esperado.Impuestos, esperado.Total), (r.Totales.Subtotal, r.Totales.Impuestos, r.Totales.Total));
            Assert.Equal(r.Totales.Total, r.Totales.Subtotal + r.Totales.Impuestos);
            Assert.All(r.Lineas, l => Assert.Equal(l.Total, incluido ? l.Importe : l.Base + l.Impuestos.Sum(i => i.Monto)));
            if (incluido)
            {
                Assert.All(r.Lineas, l => Assert.Equal(l.Importe, l.Base + l.Impuestos.Sum(i => i.Monto)));
            }

            if (realista && incluido)
            {
                // Con datos de mostrador ningún importe pasa de seis decimales: el total es, sin más, la suma exacta de cantidad × precio × (1 − descuento) a centavos.
                Assert.Equal(VentaIndependiente.TotalSinRedondeosIntermedios(independientes, incluido), r.Totales.Total);
            }
        }
    }

    // ---------- criterio 2: un solo descuento, el mayor ----------

    [Fact]
    public void BR_VEN_004_un_solo_descuento_por_linea_el_mayor_y_nunca_se_suman()
    {
        var l = CalculadoraDePrecios.CalcularLinea(
            Linea(1m, 200m, descuentoManual: 5m, candidatos: [new("cliente", 8m), new("promocion", 12m), new("categoria", 3m)], impuestos: []), true, SinLimite);

        Assert.Equal(("promocion", 12m, 24m), (l.Descuento.Tipo, l.Descuento.Porcentaje, l.Descuento.Monto));
        Assert.Equal(176m, l.Importe); // sumados (28 %) serían 144; encadenados, 149.57
        Assert.Equal(["promocion"], l.Descuentos.Where(d => d.Aplicado).Select(d => d.Tipo));
        Assert.All(l.Descuentos.Where(d => !d.Aplicado), d => Assert.Equal("noEsElMayor", d.MotivoNoAplicado));
        Assert.Equal(4, l.Descuentos.Count);
    }

    [Fact]
    public void BR_VEN_004_en_empate_gana_el_primero_del_orden_y_el_manual_solo_gana_si_es_estrictamente_mayor()
    {
        var empate = CalculadoraDePrecios.CalcularLinea(Linea(1m, 100m, descuentoManual: 8m, candidatos: [new("cliente", 8m), new("producto", 8m)]), true, SinLimite);
        Assert.Equal("producto", empate.Descuento.Tipo);
        Assert.Empty(empate.Excepciones);

        var todos = CalculadoraDePrecios.CalcularLinea(
            Linea(1m, 100m, descuentoManual: 8m, candidatos: [new("cliente", 8m), new("categoria", 8m), new("producto", 8m), new("volumen", 8m), new("promocion", 8m)]), true, SinLimite);
        Assert.Equal("promocion", todos.Descuento.Tipo);
        Assert.Equal(["promocion", "volumen", "producto", "categoria", "cliente", "manual"], todos.Descuentos.Select(d => d.Tipo));

        var manualMayor = CalculadoraDePrecios.CalcularLinea(Linea(1m, 100m, descuentoManual: 8.0001m, candidatos: [new("cliente", 8m)]), true, SinLimite);
        Assert.Equal("manual", manualMayor.Descuento.Tipo);
    }

    [Fact]
    public void BR_VEN_005_un_descuento_fuera_de_vigencia_o_sobre_su_tope_no_se_aplica_ni_se_recorta()
    {
        var l = CalculadoraDePrecios.CalcularLinea(
            Linea(1m, 100m, candidatos: [new("cliente", 30m, "sobreTope"), new("promocion", 20m, "fueraDeVigencia"), new("producto", 5m)]), true, SinLimite);

        Assert.Equal(("producto", 5m), (l.Descuento.Tipo, l.Descuento.Porcentaje));
        Assert.Equal("sobreTope", l.Descuentos.Single(d => d.Tipo == "cliente").MotivoNoAplicado);
        Assert.Equal("fueraDeVigencia", l.Descuentos.Single(d => d.Tipo == "promocion").MotivoNoAplicado);

        var sinNinguno = CalculadoraDePrecios.CalcularLinea(Linea(1m, 100m, candidatos: [new("cliente", 30m, "sobreTope")]), true, SinLimite);
        Assert.Equal(("ninguno", 0m, 0m), (sinNinguno.Descuento.Tipo, sinNinguno.Descuento.Porcentaje, sinNinguno.Descuento.Monto));
        Assert.Equal(100m, sinNinguno.Importe);
    }

    [Fact]
    public void N6_un_precio_a_mano_no_recibe_ademas_el_descuento_del_cliente_ni_ningun_otro()
    {
        var l = CalculadoraDePrecios.CalcularLinea(Linea(2m, 100m, manual: 90m, candidatos: [new("cliente", 8m), new("promocion", 12m)], impuestos: []), true, SinLimite);

        Assert.Equal(("ninguno", 0m, 0m), (l.Descuento.Tipo, l.Descuento.Porcentaje, l.Descuento.Monto));
        Assert.Empty(l.Descuentos);
        Assert.Equal((180m, 180m, 100m, 90m), (l.ImporteBruto, l.Importe, l.PrecioLista, l.PrecioUsado));
        Assert.True(l.PrecioEsManual);
        Assert.Throws<ArgumentException>(() => CalculadoraDePrecios.CalcularLinea(Linea(1m, 100m, manual: 90m, descuentoManual: 5m), true, SinLimite));
    }

    [Fact]
    public void DEC_131_2_sin_tope_definido_el_limite_es_cero_y_todo_descuento_o_precio_a_mano_pide_autorizacion()
    {
        Assert.Equal(0m, LimitesDeQuienVende.Efectivo(null));
        Assert.Equal(7.5m, LimitesDeQuienVende.Efectivo(7.5m));
        var sinDefinir = new LimitesDeQuienVende(LimitesDeQuienVende.Efectivo(null), LimitesDeQuienVende.Efectivo(null));

        var descuento = Assert.Single(CalculadoraDePrecios.CalcularLinea(Linea(1m, 100m, descuentoManual: 0.5m), true, sinDefinir).Excepciones);
        Assert.Equal((TipoDeExcepcion.Descuento, 0.5m, 0m, "ven.descuento.autorizar", UnidadDeValor.Porcentaje), (descuento.Tipo, descuento.Valor, descuento.Limite, descuento.Accion, descuento.Unidad));

        var precio = Assert.Single(CalculadoraDePrecios.CalcularLinea(Linea(1m, 200m, manual: 190m), true, sinDefinir).Excepciones);
        Assert.Equal((TipoDeExcepcion.Precio, 5m, 0m, "ven.precio.autorizar", UnidadDeValor.Porcentaje), (precio.Tipo, precio.Valor, precio.Limite, precio.Accion, precio.Unidad));

        // Hacia arriba también es una diferencia contra la lista (valor absoluto); el mismo precio de la lista no es excepción.
        Assert.Equal(5m, Assert.Single(CalculadoraDePrecios.CalcularLinea(Linea(1m, 200m, manual: 210m), true, sinDefinir).Excepciones).Valor);
        Assert.Empty(CalculadoraDePrecios.CalcularLinea(Linea(1m, 200m, manual: 200m), true, sinDefinir).Excepciones);
    }

    [Fact]
    public void BR_VEN_005_el_descuento_a_mano_pide_autorizacion_solo_si_es_el_elegido_y_pasa_del_limite()
    {
        var limites = new LimitesDeQuienVende(10m, 4m);

        Assert.Empty(CalculadoraDePrecios.CalcularLinea(Linea(1m, 100m, descuentoManual: 10m), true, limites).Excepciones);
        Assert.Equal((10.01m, 10m), Assert.Single(CalculadoraDePrecios.CalcularLinea(Linea(1m, 100m, descuentoManual: 10.01m), true, limites).Excepciones) is var e ? (e.Valor, e.Limite) : default);

        // El manual de 30 % no es el elegido porque la promoción es mayor: no hay nada que autorizar.
        Assert.Empty(CalculadoraDePrecios.CalcularLinea(Linea(1m, 100m, descuentoManual: 30m, candidatos: [new("promocion", 35m)]), true, limites).Excepciones);

        Assert.Empty(CalculadoraDePrecios.CalcularLinea(Linea(1m, 100m, manual: 96m), true, limites).Excepciones);
        Assert.Equal(4.5m, Assert.Single(CalculadoraDePrecios.CalcularLinea(Linea(1m, 100m, manual: 95.5m), true, limites).Excepciones).Valor);
    }

    [Fact]
    public void BR_VEN_006_el_margen_se_mide_sobre_el_precio_sin_impuesto_ya_descontado_y_no_revela_el_costo()
    {
        // Lista 116 con impuesto incluido: 100 sin impuesto. Costo 80: margen 20 %. Con mínimo 20 pasa; con 20.01 pide autorización.
        Assert.Empty(CalculadoraDePrecios.CalcularLinea(Linea(1m, 116m, costo: 80m, margen: 20m), true, SinLimite).Excepciones);
        var bajo = Assert.Single(CalculadoraDePrecios.CalcularLinea(Linea(1m, 116m, costo: 80m, margen: 20.01m), true, SinLimite).Excepciones);
        Assert.Equal((TipoDeExcepcion.Margen, 100m, 0m, "ven.precio.autorizar", UnidadDeValor.Importe), (bajo.Tipo, bajo.Valor, bajo.Limite, bajo.Accion, bajo.Unidad));

        // Con 10 % de descuento el precio sin impuesto es 90: margen 11.11 %, bajo un mínimo de 15.
        var descontado = Assert.Single(CalculadoraDePrecios.CalcularLinea(Linea(2m, 116m, candidatos: [new("cliente", 10m)], costo: 80m, margen: 15m), true, SinLimite).Excepciones);
        Assert.Equal(90m, descontado.Valor);

        // Sin costo, con costo cero o sin mínimo definido no se revisa (duda N2).
        Assert.Empty(CalculadoraDePrecios.CalcularLinea(Linea(1m, 116m, costo: null, margen: 50m), true, SinLimite).Excepciones);
        Assert.Empty(CalculadoraDePrecios.CalcularLinea(Linea(1m, 116m, costo: 0m, margen: 50m), true, SinLimite).Excepciones);
        Assert.Empty(CalculadoraDePrecios.CalcularLinea(Linea(1m, 116m, costo: 200m, margen: null), true, SinLimite).Excepciones);

        // Un precio a mano bajo el margen pide las dos: la del precio y la del margen, que comparten acción y se distinguen por la unidad.
        var dos = CalculadoraDePrecios.CalcularLinea(Linea(1m, 116m, manual: 92.8m, costo: 80m, margen: 20m), true, LimitesDeQuienVende.SinDefinir).Excepciones;
        Assert.Equal([TipoDeExcepcion.Precio, TipoDeExcepcion.Margen], dos.Select(x => x.Tipo));
        Assert.Equal(80m, dos[1].Valor);
    }
}
