using Plataforma.Herramientas.GeneradorDemo.Validacion;
using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>CP-DEMO-205: el validador detecta cada violación sembrada en filas de prueba (sin base y sin tocar la demo). Literales propios (L4).</summary>
public sealed class ReglasDeConsistenciaPruebas
{
    private static readonly Guid Empresa = Guid.Parse("0193a000-0000-7000-8000-000000000001");
    private static readonly Guid Sucursal = Guid.Parse("0193a000-0000-7000-8000-000000000002");
    private static readonly Guid Turno = Guid.Parse("0193a000-0000-7000-8000-000000000003");
    private static readonly Guid Venta = Guid.Parse("0193a000-0000-7000-8000-000000000004");
    private static readonly Guid Producto = Guid.Parse("0193a000-0000-7000-8000-000000000005");
    private static readonly Guid Piso = Guid.Parse("0193a000-0000-7000-8000-000000000006");
    private static readonly Guid Corte = Guid.Parse("0193a000-0000-7000-8000-000000000007");
    private static readonly Guid Autorizacion = Guid.Parse("0193a000-0000-7000-8000-000000000008");
    private static readonly DateOnly Desde = new(2026, 9, 1);
    private static readonly DateOnly Hasta = new(2026, 9, 7);

    // 2026-09-03 10:15 en la Ciudad de México (UTC−6) = 16:15 UTC.
    private static readonly DateTime Cobro = new(2026, 9, 3, 16, 15, 0, DateTimeKind.Utc);

    // Los 17 nombres de catálogo, con literales propios (L4); las filas son inventadas (suman 170).
    private static readonly string[] Diecisiete =
    [
        "c_FormaPago", "c_MetodoPago", "c_TipoDeComprobante", "c_Exportacion", "c_RegimenFiscal", "c_UsoCFDI", "c_ClaveProdServ", "c_ClaveUnidad", "c_ObjetoImp",
        "c_Impuesto", "c_TipoFactor", "c_TasaOCuota", "c_TipoRelacion", "c_Periodicidad", "c_Meses", "c_Moneda", "c_CodigoPostal",
    ];

    private static CatalogosSatV CatalogosCompletos() => new(1, 170, [.. Diecisiete.Select(n => (n, 10))]);

    private static DatosDeValidacion Consistentes() => new(
        [new DocumentoV(Venta, "V-000417", "confirmado", 2417.63m, 333.47m, 2417.63m, false, new DateOnly(2026, 9, 3), Cobro, Empresa, Sucursal)],
        [new LineaV(Guid.NewGuid(), Venta, 1500.10m, 206.91m), new LineaV(Guid.NewGuid(), Venta, 584.06m, 126.56m)],
        [
            new PagoV(Guid.NewGuid(), Turno, 1500m, 0m, "ven.documento", Venta, null, Cobro, Empresa, Sucursal),
            new PagoV(Guid.NewGuid(), Turno, 1000m, 82.37m, "ven.documento", Venta, null, Cobro, Empresa, Sucursal),
        ],
        [new TurnoV(Turno, "cerrado", Cobro.AddHours(-2), Cobro.AddHours(8), Empresa, Sucursal, 500m)],
        [
            new MovimientoV(Guid.NewGuid(), 10, Producto, Piso, 1, 12m, 12m, new DateTime(2026, 8, 31, 14, 0, 0, DateTimeKind.Utc), Empresa, Sucursal),
            new MovimientoV(Guid.NewGuid(), 11, Producto, Piso, -1, 3m, 9m, Cobro, Empresa, Sucursal),
        ],
        [new SaldoV(Producto, Piso, 9m)],
        Empresa, Sucursal, Desde, Hasta,
        // Corte con faltante de 20 autorizado: efectivo esperado = 500 de fondo + 1500 + (1000 − 82.37) − 400 de retiro = 2517.63.
        Cortes: [new CorteV(Corte, Turno, -20m, 5m, Autorizacion)],
        FormasDeCorte: [new CorteFormaV(Corte, "efectivo", 2497.63m, 2517.63m, -20m)],
        MovimientosDeCaja: [new MovimientoDeCajaV(Turno, "retiro", 400m)],
        CatalogosSat: CatalogosCompletos());

    private static ResultadoDeRegla De(DatosDeValidacion d, string codigo) => ReglasDeConsistencia.Evaluar(d).Single(r => r.Codigo == codigo);

    [Fact]
    public void CP_DEMO_205_Datos_consistentes_no_tienen_violaciones()
    {
        var reglas = ReglasDeConsistencia.Evaluar(Consistentes());
        Assert.Equal(20, reglas.Count);
        Assert.All(reglas, r => Assert.True(r.Violaciones == 0, $"{r.Codigo}: {string.Join(", ", r.Muestras)}"));
    }

    private static readonly Guid LineaDeOrden = Guid.Parse("0193a000-0000-7000-8000-0000000000b1");
    private static readonly Guid RecepcionParcial = Guid.Parse("0193a000-0000-7000-8000-0000000000b2");
    private static readonly Guid RecepcionResto = Guid.Parse("0193a000-0000-7000-8000-0000000000b3");

    private static List<EscenarioComercialV> ComercialesCompletos() => [.. ReglasDeConsistencia.EscenariosComerciales.Select((x, i) => new EscenarioComercialV(x.Escenario, i + 2))];

    /// <summary>Una línea de orden de 4 piezas recibida en dos partes (2 y 2), cada recepción con su entrada en INV.</summary>
    private static DatosDeValidacion ConOrden(IReadOnlyList<EscenarioComercialV>? escenarios = null, decimal recibida = 4m, decimal? movimientoParcial = 2m, int? sentidoResto = 1) =>
        Consistentes() with
        {
            EscenariosComerciales = escenarios ?? ComercialesCompletos(),
            LineasDeOrden = [new LineaDeOrdenV(LineaDeOrden, 4m, recibida)],
            RecepcionesDeOrden = [new RecepcionDeOrdenV(RecepcionParcial, 2m, 0m, movimientoParcial, 1), new RecepcionDeOrdenV(RecepcionResto, 2m, 0m, 2m, sentidoResto)],
        };

    [Fact]
    public void IT_595_RC19_RC20_Cotizaciones_y_orden_completas_no_violan()
    {
        Assert.All(ReglasDeConsistencia.Evaluar(ConOrden()), r => Assert.True(r.Violaciones == 0, $"{r.Codigo}: {string.Join(", ", r.Muestras)}"));
        Assert.Equal(ReglasDeConsistencia.EscenariosComerciales.Length, De(ConOrden(), "RC-19").Revisados);
        Assert.Equal(3, De(ConOrden(), "RC-20").Revisados);
    }

    /// <summary>Mutación 1 de IT-595: sin cotizaciones (en cualquiera de sus estados), la validación no pasa.</summary>
    [Theory]
    [InlineData("cotización vigente")]
    [InlineData("cotización convertida en venta")]
    [InlineData("cotización perdida")]
    [InlineData("cotización vencida")]
    [InlineData("orden enviada con recepción parcial")]
    public void IT_595_M1_RC19_Sin_cotizaciones_o_sin_orden_parcial_viola(string escenario)
    {
        var sinUno = ComercialesCompletos().Select(x => x.Escenario == escenario ? x with { Filas = 0 } : x).ToList();
        var r = De(ConOrden(sinUno), "RC-19");
        Assert.Equal(1, r.Violaciones);
        Assert.Equal([escenario], r.Muestras);
    }

    [Fact]
    public void IT_595_M1_RC17_Sin_cotizaciones_ni_ordenes_en_la_base_viola()
    {
        var exigidas = Validador.TablasDePantallas(conHistorial: true);
        Assert.Contains(("VEN", "ven_cotizacion"), exigidas);
        Assert.Contains(("COM", "com_orden"), exigidas);
        Assert.Contains(("COM", "com_requisicion"), exigidas);
        Assert.Contains(("COM", "com_cotizacion_proveedor"), exigidas);
        var vacias = Consistentes() with { TablasDeModulos = [.. exigidas.Select(t => new TablaDeModuloV(t.Modulo, t.Tabla, t.Tabla is "ven_cotizacion" ? 0 : 5))] };
        Assert.Equal(["VEN.ven_cotizacion"], De(vacias, "RC-17").Muestras);
    }

    /// <summary>Mutación 2 de IT-595: una orden recibida parcialmente que deja la existencia mal (movimiento que no es lo recibido, o de más) viola.</summary>
    [Fact]
    public void IT_595_M2_RC20_Recepcion_parcial_que_deja_la_existencia_mal_viola()
    {
        Assert.Equal(["recepción " + RecepcionParcial], De(ConOrden(movimientoParcial: 4m), "RC-20").Muestras);
        Assert.Equal(["recepción " + RecepcionParcial], De(ConOrden(movimientoParcial: null), "RC-20").Muestras);
        Assert.Equal(["recepción " + RecepcionResto], De(ConOrden(sentidoResto: -1), "RC-20").Muestras);
        Assert.Equal(["línea de orden " + LineaDeOrden], De(ConOrden(recibida: 6m), "RC-20").Muestras);
    }

    private static readonly Guid LineaDeTaller = Guid.Parse("0193a000-0000-7000-8000-0000000000a1");
    private static readonly Guid EntregaDeTaller = Guid.Parse("0193a000-0000-7000-8000-0000000000a2");
    private static readonly Guid DevolucionDeTaller = Guid.Parse("0193a000-0000-7000-8000-0000000000a3");

    /// <summary>Los escenarios de §2 bis, todos con filas (conteos inventados).</summary>
    private static List<EscenarioDeTallerV> EscenariosCompletos() => [.. ReglasDeConsistencia.EscenariosDelTaller.Select((x, i) => new EscenarioDeTallerV(x.Escenario, i + 3))];

    /// <summary>Una refacción del taller: 2 entregadas y 1 devuelta, consumo 1, cada una con su movimiento de INV.</summary>
    private static DatosDeValidacion ConTaller(IReadOnlyList<EscenarioDeTallerV>? escenarios = null, decimal consumida = 1m, decimal? cantidadMovimiento = 2m, int? sentidoDevolucion = 1) =>
        Consistentes() with
        {
            EscenariosDeTaller = escenarios ?? EscenariosCompletos(),
            ConsumosDeTaller = [new ConsumoDeTallerV(LineaDeTaller, consumida, 2m, 1m)],
            EntregasDeTaller = [new EntregaDeTallerV(EntregaDeTaller, "entrega", 2m, cantidadMovimiento, -1), new EntregaDeTallerV(DevolucionDeTaller, "devolucion", 1m, 1m, sentidoDevolucion)],
        };

    [Fact]
    public void IT_583_RC14_RC15_Taller_completo_y_cuadrado_no_viola()
    {
        Assert.Equal(34, ReglasDeConsistencia.EscenariosDelTaller.Length);
        Assert.All(ReglasDeConsistencia.Evaluar(ConTaller()), r => Assert.True(r.Violaciones == 0, $"{r.Codigo}: {string.Join(", ", r.Muestras)}"));
        Assert.Equal(34, De(ConTaller(), "RC-14").Revisados);
        Assert.Equal(3, De(ConTaller(), "RC-15").Revisados);
    }

    [Theory]
    [InlineData("orden en espera de refacción")]
    [InlineData("orden retrasada (abierta con fecha prometida vencida)")]
    [InlineData("anticipo aplicado al cierre")]
    [InlineData("recomendaciones pendientes")]
    public void IT_583_M1_RC14_Falta_un_escenario_del_taller_y_viola(string escenario)
    {
        var sinUno = EscenariosCompletos().Select(x => x.Escenario == escenario ? x with { Filas = 0 } : x).ToList();
        var r = De(ConTaller(sinUno), "RC-14");
        Assert.Equal(1, r.Violaciones);
        Assert.Equal([escenario], r.Muestras);
    }

    [Fact]
    public void IT_583_M2_RC15_Consumo_o_movimiento_que_no_cuadra_viola()
    {
        Assert.Equal(["línea " + LineaDeTaller], De(ConTaller(consumida: 2m), "RC-15").Muestras);
        Assert.Equal(["entrega " + EntregaDeTaller], De(ConTaller(cantidadMovimiento: 1m), "RC-15").Muestras);
        Assert.Equal(["entrega " + EntregaDeTaller], De(ConTaller(cantidadMovimiento: null), "RC-15").Muestras);
        Assert.Equal(["devolucion " + DevolucionDeTaller], De(ConTaller(sentidoDevolucion: -1), "RC-15").Muestras);
    }

    [Fact]
    public void IT_583_RC04_Documento_del_taller_por_cobrar_y_con_anticipo_aplicado_no_viola()
    {
        // Cerrado con 500 de anticipo aplicado y aún sin cobro: importe_pagado 0 (VEN no suma el anticipo ahí); la orden sigue en lista para entrega.
        var id = Guid.NewGuid();
        var porCobrar = new DocumentoV(id, "V-000900", "confirmado", 950m, 131.03m, 0m, false, new DateOnly(2026, 9, 3), Cobro, Empresa, Sucursal, "tal.orden", 500m, "lista_entrega");
        DatosDeValidacion Con(DocumentoV x, decimal cobrado = 0m) => Consistentes() with
        {
            Documentos = [.. Consistentes().Documentos, x],
            Pagos = cobrado == 0m ? Consistentes().Pagos : [.. Consistentes().Pagos, new PagoV(Guid.NewGuid(), Turno, cobrado, 0m, "ven.documento", id, null, Cobro, Empresa, Sucursal)],
        };
        Assert.Equal(0, De(Con(porCobrar), "RC-04").Violaciones);
        Assert.Equal(0, De(Con(porCobrar with { ImportePagado = 450m, EstadoDeOrigen = "entregada" }, 450m), "RC-04").Violaciones);
        Assert.Equal(1, De(Con(porCobrar with { OrigenTipo = null }), "RC-04").Violaciones);
        Assert.Equal(1, De(Con(porCobrar with { ImportePagado = 450m }), "RC-04").Violaciones);
        Assert.Equal(1, De(Con(porCobrar with { AnticiposAplicados = 951m }), "RC-04").Violaciones);
    }

    [Fact]
    public void IT_583_RC04_Documento_del_taller_entregado_sin_cobrar_o_cobrado_a_medias_viola()
    {
        var id = Guid.NewGuid();
        var entregado = new DocumentoV(id, "V-000901", "confirmado", 950m, 131.03m, 0m, false, new DateOnly(2026, 9, 3), Cobro, Empresa, Sucursal, "tal.orden", 0m, "entregada");
        DatosDeValidacion Con(DocumentoV x, decimal cobrado = 0m) => Consistentes() with
        {
            Documentos = [.. Consistentes().Documentos, x],
            Pagos = cobrado == 0m ? Consistentes().Pagos : [.. Consistentes().Pagos, new PagoV(Guid.NewGuid(), Turno, cobrado, 0m, "ven.documento", id, null, Cobro, Empresa, Sucursal)],
        };
        Assert.Equal(["V-000901"], De(Con(entregado), "RC-04").Muestras);
        Assert.Equal(["V-000901"], De(Con(entregado with { ImportePagado = 200m }, 200m), "RC-04").Muestras);
        Assert.Equal(["V-000901"], De(Con(entregado with { ImportePagado = 200m, EstadoDeOrigen = "lista_entrega" }, 200m), "RC-04").Muestras);
        Assert.Equal(["V-000901"], De(Con(entregado with { ImportePagado = 200m, EstadoDeOrigen = null }, 200m), "RC-04").Muestras);
        Assert.Equal(0, De(Con(entregado with { ImportePagado = 950m }, 950m), "RC-04").Violaciones);
    }

    private static DatosDeValidacion ConDocumentoDeTaller(DocumentoV x, decimal cobrado) => Consistentes() with
    {
        Documentos = [.. Consistentes().Documentos, x],
        Pagos = cobrado == 0m ? Consistentes().Pagos : [.. Consistentes().Pagos, new PagoV(Guid.NewGuid(), Turno, cobrado, 0m, "ven.documento", x.Id, null, Cobro, Empresa, Sucursal)],
    };

    private static DocumentoV Taller(string folio, decimal pagado, decimal anticipos, decimal saldoFavor, decimal total = 950m, bool entregado = true) =>
        new(Guid.NewGuid(), folio, "confirmado", total, 131.03m, pagado, false, new DateOnly(2026, 9, 3), Cobro, Empresa, Sucursal, "tal.orden", anticipos, entregado ? "entregada" : "lista_entrega", saldoFavor);

    [Fact]
    public void IT_763_RC04_Documento_del_taller_pagado_en_parte_y_el_resto_con_saldo_a_favor_no_viola()
    {
        // BR-FIN (FR-FIN-012): pagado 612.37 en caja + 337.63 de saldo a favor = 950.00; el saldo a favor no entra en importe_pagado.
        var d = Taller("V-000910", 612.37m, 0m, 337.63m);
        Assert.Equal(0, De(ConDocumentoDeTaller(d, 612.37m), "RC-04").Violaciones);
    }

    [Fact]
    public void IT_763_RC04_Saldo_a_favor_que_hace_exceder_el_total_viola_y_muestra_el_folio()
    {
        var d = Taller("V-000911", 612.37m, 0m, 337.64m);
        Assert.Equal(["V-000911"], De(ConDocumentoDeTaller(d, 612.37m), "RC-04").Muestras);
        Assert.Equal(["V-000911"], De(ConDocumentoDeTaller(Taller("V-000911", 612.37m, 10.01m, 337.63m), 612.37m), "RC-04").Muestras);
        // Por cobrar (la igualdad no aplica): solo la cota "no excede el total" lo detecta.
        Assert.Equal(["V-000915"], De(ConDocumentoDeTaller(Taller("V-000915", 0m, 0m, 950.01m, entregado: false), 0m), "RC-04").Muestras);
    }

    [Fact]
    public void IT_763_RC04_Saldo_a_favor_anticipo_y_pago_cuadran_al_centavo_y_un_centavo_sin_cubrir_viola()
    {
        Assert.Equal(0, De(ConDocumentoDeTaller(Taller("V-000912", 412.37m, 300.01m, 237.62m), 412.37m), "RC-04").Violaciones);
        Assert.Equal(["V-000913"], De(ConDocumentoDeTaller(Taller("V-000913", 412.37m, 300.01m, 237.61m), 412.37m), "RC-04").Muestras);
        // Por cobrar (sin entregar): admitido con saldo a favor parcial y sin cobro.
        Assert.Equal(0, De(ConDocumentoDeTaller(Taller("V-000914", 0m, 0m, 200.17m, entregado: false), 0m), "RC-04").Violaciones);
    }

    [Fact]
    public void IT_763_RC17_La_tabla_de_saldo_a_favor_aplicado_se_exige_desde_8_dias_y_vacia_viola()
    {
        Assert.False(ReglasDeConsistencia.TablaExigidaConDias("fin_saldo_favor_aplicacion", 7));
        Assert.True(ReglasDeConsistencia.TablaExigidaConDias("fin_saldo_favor_aplicacion", 8));
        Assert.True(ReglasDeConsistencia.TablaExigidaConDias("fin_saldo_favor", 7));
        var vacia = Consistentes() with { TablasDeModulos = [new TablaDeModuloV("FIN", "fin_saldo_favor_aplicacion", 0)] };
        Assert.Equal(["FIN.fin_saldo_favor_aplicacion"], De(vacia, "RC-17").Muestras);
    }

    [Fact]
    public void IT_583_RC14_Con_7_dias_se_exigen_las_etapas_posibles_y_con_20_todas()
    {
        string[] siete = [.. ReglasDeConsistencia.EscenariosDelTaller.Where(x => x.DiasMinimos <= 7).Select(x => x.Escenario)];
        Assert.Contains("orden en control de calidad", siete);
        Assert.Contains("orden retrasada (abierta con fecha prometida vencida)", siete);
        Assert.DoesNotContain("orden entregada", siete);
        Assert.Equal(14, siete.Length);
        Assert.All(ReglasDeConsistencia.EscenariosDelTaller, x => Assert.InRange(x.DiasMinimos, 1, 20));
    }

    [Fact]
    public void CP_DEMO_471_RC13_Una_base_sin_catalogos_del_SAT_viola()
    {
        Assert.Equal(19, De(Consistentes() with { CatalogosSat = null }, "RC-13").Revisados);
        Assert.Equal(19, De(Consistentes() with { CatalogosSat = null }, "RC-13").Violaciones);
        Assert.Equal(0, De(Consistentes(), "RC-13").Violaciones);
    }

    [Fact]
    public void CP_DEMO_471_RC13_Falta_un_catalogo_o_quedo_vacio()
    {
        var sinMeses = new CatalogosSatV(1, 160, [.. Diecisiete.Where(n => n != "c_Meses").Select(n => (n, 10))]);
        var r = De(Consistentes() with { CatalogosSat = sinMeses }, "RC-13");
        Assert.Equal(1, r.Violaciones);
        Assert.Equal("c_Meses", Assert.Single(r.Muestras));
        var vacio = new CatalogosSatV(1, 160, [.. Diecisiete.Select(n => (n, n == "c_Moneda" ? 0 : 10))]);
        Assert.Equal("c_Moneda", Assert.Single(De(Consistentes() with { CatalogosSat = vacio }, "RC-13").Muestras));
    }

    [Fact]
    public void CP_DEMO_471_RC13_Version_vigente_repetida_o_suma_distinta()
    {
        Assert.Equal(1, De(Consistentes() with { CatalogosSat = CatalogosCompletos() with { VersionesVigentes = 2 } }, "RC-13").Violaciones);
        Assert.Equal(1, De(Consistentes() with { CatalogosSat = CatalogosCompletos() with { FilasDeLaVersion = 171 } }, "RC-13").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_M4_Saldo_distinto_de_la_suma_de_movimientos()
    {
        var d = Consistentes() with { Saldos = [new SaldoV(Producto, Piso, 10m)] };
        Assert.Equal(1, De(d, "RC-05").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_Kardex_con_existencia_resultante_rota()
    {
        var d = Consistentes();
        d = d with { Movimientos = [d.Movimientos[0], d.Movimientos[1] with { ExistenciaResultante = 8m }] };
        Assert.Equal(1, De(d, "RC-06").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_M5_Pagos_distintos_del_total()
    {
        var d = Consistentes();
        d = d with { Pagos = [d.Pagos[0], d.Pagos[1] with { Cambio = 82.36m }] };
        Assert.Equal(1, De(d, "RC-04").Violaciones);
        var sinPagar = Consistentes() with { Documentos = [Consistentes().Documentos[0] with { ImportePagado = 2417.62m }] };
        Assert.Equal(1, De(sinPagar, "RC-04").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_Venta_sin_detalle_y_detalle_huerfano()
    {
        var d = Consistentes();
        var huerfana = d with { Lineas = [.. d.Lineas.Select(l => l with { DocumentoId = Guid.NewGuid() })] };
        Assert.Equal(1, De(huerfana, "RC-01").Violaciones);
        Assert.Equal(2, De(huerfana, "RC-02").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_Total_distinto_de_las_partidas()
    {
        var d = Consistentes();
        d = d with { Documentos = [d.Documentos[0] with { Impuestos = 333.48m }] };
        Assert.Equal(1, De(d, "RC-03").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_Pago_fuera_de_turno_y_turno_abierto_o_de_dos_dias()
    {
        var d = Consistentes();
        var fuera = d with { Pagos = [d.Pagos[0] with { CreadoEnUtc = Cobro.AddHours(9) }, d.Pagos[1]] };
        Assert.Equal(1, De(fuera, "RC-07").Violaciones);
        var abierto = d with { Turnos = [d.Turnos[0] with { Estado = "abierto", CerradoEnUtc = null }] };
        Assert.Equal(1, De(abierto, "RC-08").Violaciones);
        var dosDias = d with { Turnos = [d.Turnos[0] with { CerradoEnUtc = Cobro.AddHours(20) }] };
        Assert.Equal(1, De(dosDias, "RC-08").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_Estado_invalido_y_otra_sucursal()
    {
        var d = Consistentes();
        Assert.Equal(1, De(d with { Documentos = [d.Documentos[0] with { Estado = "borrador" }] }, "RC-09").Violaciones);
        Assert.Equal(1, De(d with { Turnos = [d.Turnos[0] with { SucursalId = Guid.NewGuid() }] }, "RC-10").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_M6_Fechas_con_el_reloj_real_o_fuera_del_historial()
    {
        var d = Consistentes();
        var real = new DateTime(2026, 12, 8, 9, 30, 0, DateTimeKind.Utc);
        var conRelojReal = d with { Documentos = [d.Documentos[0] with { CreadoEnUtc = real, FechaLocal = new DateOnly(2026, 12, 8) }] };
        Assert.Equal(1, De(conRelojReal, "RC-11").Violaciones);
        var fechaLocalDistinta = d with { Documentos = [d.Documentos[0] with { FechaLocal = new DateOnly(2026, 9, 4) }] };
        Assert.Equal(1, De(fechaLocalDistinta, "RC-11").Violaciones);
        var movimientoReal = d with { Movimientos = [d.Movimientos[0], d.Movimientos[1] with { CreadoEnUtc = real }] };
        Assert.Equal(1, De(movimientoReal, "RC-11").Violaciones);
    }

    [Fact]
    public void CP_DEMO_205_M4b_Sin_historial_json_RC_11_falla_en_lugar_de_omitir()
    {
        var r = De(Consistentes() with { Desde = null, Hasta = null }, "RC-11");
        Assert.Equal(4, r.Violaciones);
        Assert.All(r.Muestras, m => Assert.StartsWith("sin historial.json", m, StringComparison.Ordinal));
        var soloMaestros = Consistentes() with { Desde = null, Hasta = null, Documentos = [], Lineas = [], Pagos = [], Turnos = [], Cortes = [], FormasDeCorte = [] };
        Assert.Equal(0, De(soloMaestros, "RC-11").Violaciones);
    }

    [Fact]
    public void RC_12_M2_Corte_distinto_de_las_operaciones_del_turno()
    {
        var d = Consistentes();
        Assert.Equal(1, De(d with { MovimientosDeCaja = [] }, "RC-12").Violaciones);
        Assert.Equal(1, De(d with { MovimientosDeCaja = [new MovimientoDeCajaV(Turno, "entrada", 400m)] }, "RC-12").Violaciones);
        Assert.Equal(1, De(d with { FormasDeCorte = [d.FormasDeCorte![0] with { Diferencia = -25m }] }, "RC-12").Violaciones);
        Assert.Equal(1, De(d with { Cortes = [d.Cortes![0] with { DiferenciaTotal = 0m }] }, "RC-12").Violaciones);
        Assert.Equal(1, De(d with { Pagos = [d.Pagos[0] with { FormaPagoId = "tarjeta" }, d.Pagos[1]] }, "RC-12").Violaciones);
    }

    [Fact]
    public void RC_12_M2_Diferencia_fuera_de_tolerancia_sin_autorizacion_o_turno_cerrado_sin_corte()
    {
        var d = Consistentes();
        Assert.Equal(1, De(d with { Cortes = [d.Cortes![0] with { AutorizacionId = null }] }, "RC-12").Violaciones);
        Assert.Equal(0, De(d with { Cortes = [d.Cortes![0] with { AutorizacionId = null, Tolerancia = 20m }] }, "RC-12").Violaciones);
        var sinCorte = De(d with { Cortes = [], FormasDeCorte = [] }, "RC-12");
        Assert.Equal(1, sinCorte.Violaciones);
        Assert.StartsWith("turno sin corte", sinCorte.Muestras[0], StringComparison.Ordinal);
    }

    [Fact]
    public void M3_Volcar_y_validar_exigen_verificar_datos_en_PASA_con_al_menos_un_modulo()
    {
        var reglas = ReglasDeConsistencia.Evaluar(Consistentes());
        var sinModulos = new InformeDeValidacion(Desde, Hasta, reglas, [], "FALLA");
        Assert.Equal(0, sinModulos.Violaciones);
        Assert.False(sinModulos.Aprobado);
        Assert.Equal("verificar-datos no encontró ningún módulo", sinModulos.MotivoDeRechazo);
        var conModulo = new InformeDeValidacion(Desde, Hasta, reglas, [new ResultadoDeRegla("verificar-datos.inv.saldos", "x", 3, 0, [])], "PASA");
        Assert.True(conModulo.Aprobado);
        Assert.Null(conModulo.MotivoDeRechazo);
        Assert.False((conModulo with { VeredictoDelServidor = "FALLA" }).Aprobado);
    }

    // IT-588 (DEC-270): RC-16 y RC-17. Mutaciones de la ficha: 1 (un nombre con «DEMO» y pasa) y 2 (un módulo sin datos y pasa).
    [Fact]
    public void IT_588_RC_16_Un_nombre_que_dice_DEMO_es_violacion_y_sin_marca_pasa()
    {
        var limpia = Consistentes() with { Textos = [new TextoRevisadoV("cat_concepto.nombre", 0), new TextoRevisadoV("ter_tercero.nombre", 0)] };
        Assert.Equal(0, De(limpia, "RC-16").Violaciones);
        Assert.Equal(2, De(limpia, "RC-16").Revisados);
        var conMarca = limpia with { Textos = [new TextoRevisadoV("cat_concepto.nombre", 0), new TextoRevisadoV("ter_tercero.nombre", 3)] };
        var r = De(conMarca, "RC-16");
        Assert.Equal(1, r.Violaciones);
        Assert.Contains("ter_tercero.nombre", r.Muestras);
    }

    [Fact]
    public void IT_588_RC_17_Un_modulo_sin_filas_en_una_tabla_de_pantalla_es_violacion()
    {
        var llena = Consistentes() with { TablasDeModulos = [new TablaDeModuloV("FIS", "fis_emisor", 1), new TablaDeModuloV("CRM", "crm_etapa", 6)] };
        Assert.Equal(0, De(llena, "RC-17").Violaciones);
        var vacia = llena with { TablasDeModulos = [new TablaDeModuloV("FIS", "fis_emisor", 0), new TablaDeModuloV("CRM", "crm_etapa", 6)] };
        var r = De(vacia, "RC-17");
        Assert.Equal(1, r.Violaciones);
        Assert.Contains("FIS.fis_emisor", r.Muestras);
    }

    // IT-591 (DEC-271): RC-18. Mutaciones de la ficha: 2 (una llave guardada en la base y pasa) y 3 (emisor en producción y pasa).
    [Fact]
    public void IT_591_RC_18_Llave_en_la_base_emisor_fuera_de_pruebas_o_CP_distinto_es_violacion()
    {
        FiscalDeLaDemoV[] bien = [new("emisor de pruebas del sandbox", false), new("emisor en ambiente pruebas", false), new("sin credencial del proveedor en la base", false), new("sucursal con el código postal del emisor", false)];
        Assert.Equal(0, De(Consistentes() with { FiscalDeLaDemo = bien }, "RC-18").Violaciones);
        Assert.Equal(4, De(Consistentes() with { FiscalDeLaDemo = bien }, "RC-18").Revisados);
        foreach (var i in Enumerable.Range(0, bien.Length))
        {
            var mal = bien.Select((x, j) => j == i ? x with { Falla = true } : x).ToArray();
            var r = De(Consistentes() with { FiscalDeLaDemo = mal }, "RC-18");
            Assert.Equal(1, r.Violaciones);
            Assert.Contains(bien[i].Clave, r.Muestras);
        }
    }

    [Fact]
    public void IT_588_RC_17_La_lista_de_pantallas_cubre_todos_los_modulos_y_el_historial_solo_con_historial()
    {
        var conHistorial = Validador.TablasDePantallas(conHistorial: true);
        var sinHistorial = Validador.TablasDePantallas(conHistorial: false);
        foreach (var modulo in new[] { "CORE", "SYN", "TER", "CAT", "AUT", "INV", "COM", "VEN", "POS", "FIN", "CRM", "TAL", "FIS" })
        {
            Assert.Contains(conHistorial, t => t.Modulo == modulo);
        }

        Assert.Contains(conHistorial, t => t.Tabla == "ven_documento");
        Assert.DoesNotContain(sinHistorial, t => t.Tabla == "ven_documento");
        Assert.Contains(sinHistorial, t => t.Tabla == "fis_clave_concepto");
    }
}
