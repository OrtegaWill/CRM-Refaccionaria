namespace Plataforma.Herramientas.GeneradorDemo.Validacion;

/// <summary>
/// Un documento de VEN. <paramref name="OrigenTipo"/>: el del documento comercial que nace de otro módulo (taller); <paramref name="AnticiposAplicados"/>: lo aplicado de
/// anticipos; <paramref name="SaldoFavorAplicado"/>: lo aplicado de saldo a favor vigente (sin las reversas); <paramref name="EstadoDeOrigen"/>: el estado de la orden de taller que lo originó.
/// </summary>
public sealed record DocumentoV(
    Guid Id, string Folio, string Estado, decimal Total, decimal Impuestos, decimal ImportePagado, bool ACredito, DateOnly FechaLocal, DateTime CreadoEnUtc, Guid EmpresaId, Guid SucursalId,
    string? OrigenTipo = null, decimal AnticiposAplicados = 0m, string? EstadoDeOrigen = null, decimal SaldoFavorAplicado = 0m);

public sealed record LineaV(Guid Id, Guid DocumentoId, decimal Base, decimal Impuestos);

public sealed record PagoV(Guid Id, Guid TurnoId, decimal Importe, decimal Cambio, string PagadoTipo, Guid PagadoId, Guid? CompensaA, DateTime CreadoEnUtc, Guid EmpresaId, Guid SucursalId, string FormaPagoId = "efectivo");

public sealed record TurnoV(Guid Id, string Estado, DateTime AbiertoEnUtc, DateTime? CerradoEnUtc, Guid EmpresaId, Guid SucursalId, decimal FondoInicial = 0m);

/// <summary>Un corte vigente (<c>pos_corte</c>, tipo <c>corte</c>) con su diferencia total, su tolerancia y la autorización que la cubrió.</summary>
public sealed record CorteV(Guid Id, Guid TurnoId, decimal DiferenciaTotal, decimal Tolerancia, Guid? AutorizacionId);

/// <summary>Un renglón de <c>pos_corte_forma</c>.</summary>
public sealed record CorteFormaV(Guid CorteId, string FormaPagoId, decimal Declarado, decimal? Esperado, decimal? Diferencia);

/// <summary>Una entrada, salida o retiro de <c>pos_movimiento_caja</c>.</summary>
public sealed record MovimientoDeCajaV(Guid TurnoId, string Tipo, decimal Importe);

public sealed record MovimientoV(Guid Id, long Secuencia, Guid ConceptoId, Guid AlmacenId, int Sentido, decimal Cantidad, decimal ExistenciaResultante, DateTime CreadoEnUtc, Guid EmpresaId, Guid SucursalId);

public sealed record SaldoV(Guid ConceptoId, Guid AlmacenId, decimal Existencia);

/// <summary>Los catálogos del SAT de la versión vigente (IT-471): cuántas versiones vigentes hay, las filas que declara la versión y las filas reales por catálogo.</summary>
public sealed record CatalogosSatV(int VersionesVigentes, int FilasDeLaVersion, IReadOnlyList<(string Catalogo, int Filas)> PorCatalogo);

/// <summary>Un escenario del taller de §2 bis (DEC-269) y cuántas filas de la base lo muestran.</summary>
public sealed record EscenarioDeTallerV(string Escenario, long Filas);

/// <summary>Una línea de refacción del taller: lo consumido según TAL y la suma de sus entregas y devoluciones al técnico.</summary>
public sealed record ConsumoDeTallerV(Guid LineaId, decimal Consumida, decimal Entregado, decimal Devuelto);

/// <summary>Una entrega o devolución de refacción del taller y el movimiento de INV que la respalda (nulo si falta).</summary>
public sealed record EntregaDeTallerV(Guid Id, string Sentido, decimal Cantidad, decimal? CantidadMovimiento, int? SentidoMovimiento);

/// <summary>IT-595 (RC-19): un escenario comercial (cotizaciones de mostrador y compra por orden) y sus filas.</summary>
public sealed record EscenarioComercialV(string Escenario, long Filas);

/// <summary>IT-595 (RC-20): una línea de la compra de una orden: lo ordenado y lo recibido (suma de sus recepciones).</summary>
public sealed record LineaDeOrdenV(Guid CompraLineaId, decimal Ordenada, decimal Recibida);

/// <summary>IT-595 (RC-20): una línea de recepción de la compra de una orden y su movimiento de INV (nulos si no lo tiene).</summary>
public sealed record RecepcionDeOrdenV(Guid Id, decimal Recibida, decimal Danada, decimal? CantidadMovimiento, int? SentidoMovimiento);

/// <summary>IT-588 e IT-718 (RC-16): una columna de texto revisada y cuántas filas dicen demo, ejemplo, ficticio o «de prueba» (sin importar mayúsculas), traen CP 00000 o un teléfono de ceros.</summary>
public sealed record TextoRevisadoV(string Columna, long ConMarca);

/// <summary>IT-588 (RC-17, AC-DEMO-03): una tabla de una pantalla de un módulo y sus filas.</summary>
public sealed record TablaDeModuloV(string Modulo, string Tabla, long Filas);

/// <summary>IT-591 (DEC-271): una condición de la facturación de la demo en el sandbox y si falla (emisor en pruebas, sin llave guardada, sucursal con el CP del emisor).</summary>
public sealed record FiscalDeLaDemoV(string Clave, bool Falla);

/// <summary>Las filas que el validador revisa, leídas con consultas de solo lectura (o sembradas por las pruebas, CP-DEMO-205).</summary>
public sealed record DatosDeValidacion(
    IReadOnlyList<DocumentoV> Documentos,
    IReadOnlyList<LineaV> Lineas,
    IReadOnlyList<PagoV> Pagos,
    IReadOnlyList<TurnoV> Turnos,
    IReadOnlyList<MovimientoV> Movimientos,
    IReadOnlyList<SaldoV> Saldos,
    Guid EmpresaId,
    Guid SucursalId,
    DateOnly? Desde,
    DateOnly? Hasta,
    string ZonaHoraria = "America/Mexico_City",
    IReadOnlyList<CorteV>? Cortes = null,
    IReadOnlyList<CorteFormaV>? FormasDeCorte = null,
    IReadOnlyList<MovimientoDeCajaV>? MovimientosDeCaja = null,
    string ClaveDeEfectivo = "efectivo",
    CatalogosSatV? CatalogosSat = null,
    IReadOnlyList<EscenarioDeTallerV>? EscenariosDeTaller = null,
    IReadOnlyList<ConsumoDeTallerV>? ConsumosDeTaller = null,
    IReadOnlyList<EntregaDeTallerV>? EntregasDeTaller = null,
    IReadOnlyList<TextoRevisadoV>? Textos = null,
    IReadOnlyList<TablaDeModuloV>? TablasDeModulos = null,
    IReadOnlyList<FiscalDeLaDemoV>? FiscalDeLaDemo = null,
    IReadOnlyList<EscenarioComercialV>? EscenariosComerciales = null,
    IReadOnlyList<LineaDeOrdenV>? LineasDeOrden = null,
    IReadOnlyList<RecepcionDeOrdenV>? RecepcionesDeOrden = null);

/// <summary>Una regla del encargo §7 y lo que encontró: cuántas filas revisó y hasta cinco muestras (identificadores o folios, nunca importes de terceros reales: todo es DEMO).</summary>
public sealed record ResultadoDeRegla(string Codigo, string Descripcion, int Revisados, int Violaciones, IReadOnlyList<string> Muestras);

/// <summary>
/// Reglas de consistencia del encargo §7 (SPEC-DEMO-001 AC-DEMO-04 y AC-DEMO-05), puras sobre <see cref="DatosDeValidacion"/>. Complementan
/// las verificaciones del servidor (<c>verificar-datos</c>), que además revisan totales de VEN, saldos de FIN, huérfanos y folios por módulo.
/// </summary>
public static class ReglasDeConsistencia
{
    public const string PagoDeVenta = "ven.documento";

    /// <summary>IT-718 (D2, RC-16): lo que delata un dato de prueba, sin importar mayúsculas (REGEXP_LIKE con la opción «i»).</summary>
    public const string PatronDeTextoDeDemo = @"\bdemo(\b|_)|de ejemplo|fictici[oa]s?|valor(es)? de prueba|datos? de prueba";

    /// <summary>IT-718 (D2, RC-16): teléfono con cuatro ceros al inicio o cinco seguidos.</summary>
    public const string PatronDeTelefonoDeCeros = "^0{4}|0{5}";

    /// <summary>
    /// IT-718 (D2): tablas de texto que RC-16 no revisa. <c>core_instalacion_marca</c>: la marca tipo=demo es la identificación legítima de la demo.
    /// <c>core_parametro_definicion</c>: semilla del producto (migración de CORE), la demo no la cambia; queda como pendiente de producto.
    /// </summary>
    public static readonly IReadOnlyList<string> TablasExcluidasDeRc16 = ["core_instalacion_marca", "core_parametro_definicion"];

    /// <summary>
    /// IT-718 (D2): las columnas de texto que RC-16 revisa: todas, salvo catálogos del SAT, XML timbrado, idempotencia y bitácora (copias de lo que ya se
    /// revisa) y <see cref="TablasExcluidasDeRc16"/> (se escriben aquí y en esa lista; la prueba compara ambas).
    /// </summary>
    public const string ConsultaDeColumnasDeTexto =
        "SELECT c.table_name, c.column_name FROM information_schema.columns c JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name " +
        "WHERE c.table_schema = DATABASE() AND t.table_type = 'BASE TABLE' AND c.data_type IN ('char', 'varchar', 'tinytext', 'text', 'mediumtext', 'longtext') " +
        "AND c.table_name NOT IN ('fis_catalogo_valor', 'fis_catalogo_version', 'fis_comprobante_xml', 'core_idempotencia', 'core_bitacora', 'fis_bitacora', " +
        "'core_instalacion_marca', 'core_parametro_definicion') ORDER BY c.table_name, c.ordinal_position";

    /// <summary>
    /// IT-718 (D2): la consulta de RC-16 para una columna de texto. En <c>core_moneda</c> y <c>core_forma_pago</c> solo cuentan las filas de la empresa
    /// (<c>empresa_id</c> no nulo): las de <c>NULL</c> son semillas del producto («(valor de prueba)») y la API no las edita. Además,
    /// <c>ter_direccion.codigo_postal</c> no puede ser 00000 y, si <paramref name="revisarTelefonos"/>, una columna <c>telefono*</c> no puede ser de ceros.
    /// </summary>
    public static string ConsultaDeTexto(string tabla, string columna, bool revisarTelefonos = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tabla);
        ArgumentException.ThrowIfNullOrWhiteSpace(columna);
        var condicion = $"REGEXP_LIKE(`{columna}`, '{PatronDeTextoDeDemo.Replace("\\", "\\\\", StringComparison.Ordinal)}', 'i')";
        if (tabla == "ter_direccion" && columna == "codigo_postal")
        {
            condicion += $" OR `{columna}` = '00000'";
        }

        if (revisarTelefonos && columna.StartsWith("telefono", StringComparison.Ordinal))
        {
            condicion += $" OR REGEXP_LIKE(`{columna}`, '{PatronDeTelefonoDeCeros}')";
        }

        var soloDeEmpresa = tabla is "core_moneda" or "core_forma_pago" ? " AND empresa_id IS NOT NULL" : string.Empty;
        return $"SELECT COUNT(*) FROM `{tabla}` WHERE ({condicion}){soloDeEmpresa}";
    }
    private const int MaximoDeMuestras = 5;

    public static IReadOnlyList<ResultadoDeRegla> Evaluar(DatosDeValidacion d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var zona = TimeZoneInfo.FindSystemTimeZoneById(d.ZonaHoraria);
        DateOnly Local(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zona));
        var lineasPorDocumento = d.Lineas.ToLookup(l => l.DocumentoId);
        var documentos = d.Documentos.ToDictionary(x => x.Id);
        var turnos = d.Turnos.ToDictionary(t => t.Id);

        return
        [
            Regla("RC-01", "Toda venta tiene detalle", d.Documentos, x => !lineasPorDocumento[x.Id].Any(), x => x.Folio),
            Regla("RC-02", "Ningún detalle sin encabezado", d.Lineas, l => !documentos.ContainsKey(l.DocumentoId), l => l.Id.ToString()),
            Regla("RC-03", "Total e impuestos = suma de partidas (base + impuestos, a centavos una vez)", d.Documentos, x =>
            {
                var lineas = lineasPorDocumento[x.Id].ToList();
                return x.Total != Math.Round(lineas.Sum(l => l.Base + l.Impuestos), 2, MidpointRounding.AwayFromZero)
                    || x.Impuestos != Math.Round(lineas.Sum(l => l.Impuestos), 2, MidpointRounding.AwayFromZero);
            }, x => x.Folio),
            Regla("RC-04", "Pagos recibidos (importe − cambio) = importe pagado de la venta; de contado, pagado = total", d.Documentos, x =>
            {
                // El documento del taller (con origen) se cobra después del cierre: puede quedar por pagar mientras la unidad no se entrega y sin
                // cobros parciales (la demo no genera entregas con saldo). Lo aplicado de anticipos y de saldo a favor no entra en importe_pagado (VEN lo lleva en importe_anticipos e importe_saldo_favor y lo resta del saldo).
                var recibido = d.Pagos.Where(p => p.PagadoTipo == PagoDeVenta && p.PagadoId == x.Id && p.CompensaA is null).Sum(p => p.Importe - p.Cambio);
                var pendienteAdmitido = x.OrigenTipo is not null && x.EstadoDeOrigen != "entregada" && recibido == 0m;
                var cubierto = x.ImportePagado + x.AnticiposAplicados + x.SaldoFavorAplicado;
                return recibido != x.ImportePagado
                    || (!x.ACredito && !pendienteAdmitido && x.Estado == "confirmado" && cubierto != x.Total)
                    || cubierto > x.Total;
            }, x => x.Folio),
            Regla("RC-05", "Existencia de cada producto y almacén = suma de sus movimientos (BR-INV-002)", d.Saldos, s =>
                s.Existencia != d.Movimientos.Where(m => m.ConceptoId == s.ConceptoId && m.AlmacenId == s.AlmacenId).Sum(m => m.Sentido * m.Cantidad),
                s => $"{s.ConceptoId}/{s.AlmacenId}"),
            Regla("RC-06", "Kardex: cada existencia resultante = acumulado de los movimientos en orden", Kardex(d.Movimientos), k => k.Roto, k => k.Clave),
            Regla("RC-07", "Todo pago cae dentro de un turno válido", d.Pagos, p =>
                !turnos.TryGetValue(p.TurnoId, out var t) || p.CreadoEnUtc < t.AbiertoEnUtc || (t.CerradoEnUtc is { } c && p.CreadoEnUtc > c), p => p.Id.ToString()),
            Regla("RC-08", "Cada día cierra sus turnos: ninguno abierto y ninguno cruza de día (R3)", d.Turnos, t =>
                t.Estado != "cerrado" || t.CerradoEnUtc is not { } c || Local(c) != Local(t.AbiertoEnUtc), t => t.Id.ToString()),
            Regla("RC-09", "Estados válidos", d.Documentos.Select(x => (x.Folio, Valido: x.Estado is "confirmado" or "cancelado"))
                .Concat(d.Turnos.Select(t => (Folio: t.Id.ToString(), Valido: t.Estado is "abierto" or "cerrado"))).ToList(), e => !e.Valido, e => e.Folio),
            Regla("RC-10", "Coherencia de empresa y sucursal", Pertenencias(d), p => p.EmpresaId != d.EmpresaId || p.SucursalId != d.SucursalId, p => p.Clave),
            Regla("RC-11", "Fechas del historial: fecha local de la venta = la de su creación y dentro de desde/hasta; nada con el reloj real (AC-DEMO-05)", Fechas(d), f =>
                Local(f.CreadoEnUtc) != f.FechaLocal
                || ((d.Desde is null || d.Hasta is null) && !f.PermiteDia0)
                || (d.Desde is { } desde && Local(f.CreadoEnUtc) < desde.AddDays(f.PermiteDia0 ? -1 : 0))
                || (d.Hasta is { } hasta && Local(f.CreadoEnUtc) > hasta), f => d.Desde is null || d.Hasta is null ? "sin historial.json (desde/hasta): " + f.Clave : f.Clave),
            Regla("RC-12", "Cortes = operaciones del turno: esperado por forma = fondo + cobros − cambio ± movimientos; diferencia = declarado − esperado; fuera de tolerancia solo con autorización; todo turno cerrado tiene su corte", Cortes(d), k => k.Roto, k => k.Clave),
            Regla("RC-13", "Los 17 catálogos del SAT están cargados en la versión vigente, cada uno con filas, y suman las filas de la versión (IT-471)", CatalogosSat(d.CatalogosSat), c => c.Falla, c => c.Muestra),
            Regla("RC-14", "Taller (§2 bis, DEC-269): cada escenario posible con los días del historial tiene al menos una fila en la base",
                d.EscenariosDeTaller ?? [], x => x.Filas <= 0, x => x.Escenario),
            Regla("RC-15", "Taller: consumo de cada refacción = entregas − devoluciones al técnico, y cada entrega o devolución tiene su movimiento de INV con la misma cantidad y sentido (BR-INV-001, BR-TAL-008)",
                ConsumosDelTaller(d), x => x.Roto, x => x.Clave),
            Regla("RC-16", "Ningún nombre, descripción ni texto de la base dice demo, ejemplo, ficticio ni «de prueba» (DEC-270, IT-718), sin importar mayúsculas: la demo se distingue por su marca tipo=demo",
                d.Textos ?? [], x => x.ConMarca > 0, x => x.Columna),
            Regla("RC-17", "Todos los módulos con datos: cada tabla de una lista de pantalla tiene filas (AC-DEMO-03)",
                d.TablasDeModulos ?? [], x => x.Filas <= 0, x => x.Modulo + "." + x.Tabla),
            Regla("RC-18", "Facturación de la demo (IT-591, DEC-271): emisor de pruebas del sandbox en ambiente pruebas, ninguna credencial del proveedor en la base y la sucursal con el código postal del emisor",
                d.FiscalDeLaDemo ?? [], x => x.Falla, x => x.Clave),
            Regla("RC-19", "Cotizaciones y compra por orden (IT-595): cada escenario posible con los días del historial tiene al menos una fila en la base",
                d.EscenariosComerciales ?? [], x => x.Filas <= 0, x => x.Escenario),
            Regla("RC-20", "Órdenes de compra: lo recibido por línea no pasa de lo ordenado y cada recepción tiene su movimiento de INV con lo recibido sin dañado (BR-INV-001, BR-INV-002)",
                RecepcionesDeOrdenes(d), x => x.Roto, x => x.Clave),
        ];
    }

    private static readonly Dictionary<string, int> DiasMinimosDeTablas = new(StringComparer.Ordinal) { ["fin_saldo_favor_aplicacion"] = 8 };

    /// <summary>
    /// IT-763 (RC-17): una tabla de historial que solo se llena con cierto número de días no se exige con menos. El saldo a favor se aplica al documento del cierre técnico
    /// del taller, y con menos de 8 días ninguna orden llega a ese cierre (mismo límite que <c>tal_control_calidad_prueba</c>); desde 8 días la tabla se exige y vacía viola.
    /// </summary>
    public static bool TablaExigidaConDias(string tabla, int diasDelHistorial) => !DiasMinimosDeTablas.TryGetValue(tabla, out var minimo) || diasDelHistorial >= minimo;

    /// <summary>
    /// Los escenarios del taller que exige RC-14, en el orden del reporte: (nombre, días de historial desde los que el generador lo produce, consulta de conteo).
    /// Las diez últimas órdenes quedan una por etapa (la del día <c>fin − k</c> necesita k + 1 días); las variantes por <c>dia % 10</c> y el historial por
    /// unidad, 20. Solo SELECT. Con historial más corto, el validador exige solo los escenarios posibles.
    /// </summary>
    public static readonly (string Escenario, int DiasMinimos, string Sql)[] EscenariosDelTaller =
    [
        ("técnicos", 1, "SELECT COUNT(*) FROM tal_tecnico"),
        ("bahías", 1, "SELECT COUNT(*) FROM tal_bahia"),
        ("clientes con unidades en el taller", 1, "SELECT COUNT(DISTINCT cliente_id) FROM tal_orden"),
        ("historial por unidad (unidad con dos órdenes o más)", 20, "SELECT COUNT(*) FROM (SELECT unidad_id FROM tal_orden GROUP BY unidad_id HAVING COUNT(*) >= 2) u"),
        ("orden recibida", 1, "SELECT COUNT(*) FROM tal_orden WHERE estado = 'recibida'"),
        ("orden en diagnóstico", 2, "SELECT COUNT(*) FROM tal_orden WHERE estado = 'en_diagnostico'"),
        ("orden presupuestada", 3, "SELECT COUNT(*) FROM tal_orden WHERE estado = 'presupuestada'"),
        ("orden autorizada", 4, "SELECT COUNT(*) FROM tal_orden WHERE estado = 'autorizada'"),
        ("orden en espera de refacción", 20, "SELECT COUNT(*) FROM tal_orden WHERE estado = 'en_espera_refaccion'"),
        ("orden en proceso", 6, "SELECT COUNT(*) FROM tal_orden WHERE estado = 'en_proceso'"),
        ("orden en control de calidad", 7, "SELECT COUNT(*) FROM tal_orden WHERE estado = 'en_control_calidad'"),
        ("orden lista para entrega", 8, "SELECT COUNT(*) FROM tal_orden WHERE estado = 'lista_entrega'"),
        ("orden entregada", 20, "SELECT COUNT(*) FROM tal_orden WHERE estado = 'entregada'"),
        ("orden rechazada", 9, "SELECT COUNT(*) FROM tal_orden WHERE estado = 'rechazada'"),
        ("orden cancelada", 20, "SELECT COUNT(*) FROM tal_orden WHERE estado = 'cancelada'"),
        ("orden retrasada (abierta con fecha prometida vencida)", 4, "SELECT COUNT(*) FROM tal_orden WHERE estado NOT IN ('entregada', 'cancelada') AND fecha_prometida < (SELECT MAX(momento) FROM tal_orden_evento)"),
        ("diagnósticos (hallazgos)", 2, "SELECT COUNT(*) FROM tal_hallazgo WHERE origen <> 'rechazo'"),
        ("presupuesto autorizado", 4, "SELECT COUNT(*) FROM tal_presupuesto WHERE estado = 'autorizado' AND es_complementario = 0"),
        ("presupuesto rechazado", 9, "SELECT COUNT(*) FROM tal_presupuesto WHERE estado = 'rechazado'"),
        ("presupuesto complementario autorizado", 20, "SELECT COUNT(*) FROM tal_presupuesto WHERE estado = 'autorizado' AND es_complementario = 1"),
        ("presupuesto complementario pendiente", 10, "SELECT COUNT(*) FROM tal_presupuesto WHERE estado = 'enviado' AND es_complementario = 1"),
        ("autorización parcial", 20, "SELECT COUNT(*) FROM tal_autorizacion WHERE resultado = 'parcial'"),
        ("refacciones consumidas", 6, "SELECT COUNT(*) FROM tal_orden_linea WHERE tipo = 'refaccion' AND cantidad_consumida > 0"),
        ("refacción devuelta al almacén", 20, "SELECT COUNT(*) FROM tal_entrega_refaccion WHERE sentido = 'devolucion'"),
        ("actividades con tiempo registrado", 6, "SELECT COUNT(*) FROM tal_actividad_tramo WHERE fin IS NOT NULL"),
        ("control de calidad", 8, "SELECT COUNT(*) FROM tal_control_calidad"),
        ("cierre técnico con documento", 8, "SELECT COUNT(*) FROM tal_cierre WHERE documento_id IS NOT NULL"),
        ("cobro del documento del taller", 20, "SELECT COUNT(*) FROM pos_pago p JOIN ven_documento d ON d.id = p.pagado_id WHERE p.pagado_tipo = 'ven.documento' AND d.origen_tipo = 'tal.orden'"),
        ("entrega de la unidad", 20, "SELECT COUNT(*) FROM tal_entrega"),
        ("anticipo de una orden", 20, "SELECT COUNT(*) FROM ven_anticipo WHERE origen_tipo = 'tal.orden'"),
        ("anticipo aplicado al cierre", 20, "SELECT COUNT(*) FROM ven_anticipo_aplicacion a JOIN ven_anticipo v ON v.id = a.anticipo_id WHERE v.origen_tipo = 'tal.orden' AND a.tipo = 'aplicacion'"),
        ("garantías otorgadas", 20, "SELECT COUNT(*) FROM tal_garantia"),
        ("reingreso por garantía (consumo no cobrado)", 20, "SELECT COUNT(*) FROM tal_consumo_no_cobrado WHERE clasificacion = 'garantia'"),
        ("recomendaciones pendientes", 20, "SELECT COUNT(*) FROM tal_hallazgo WHERE clase = 'recomendacion' AND estado = 'abierto'"),
    ];

    /// <summary>
    /// Los escenarios de cotizaciones y compra por orden que exige RC-19 (IT-595), con los días de historial desde los que el generador los produce:
    /// cotización del día 2 convertida (caja del gerente), del 3 perdida, la del día 0 vence en el día 6 (vigencia 5); la orden del día 0 es parcial y se completa en el 2;
    /// la requisición rechazada es del día 3. Solo SELECT.
    /// </summary>
    public static readonly (string Escenario, int DiasMinimos, string Sql)[] EscenariosComerciales =
    [
        ("cotización vigente", 1, "SELECT COUNT(*) FROM ven_cotizacion WHERE estado = 'abierta'"),
        ("cotización convertida en venta", 3, "SELECT COUNT(*) FROM ven_cotizacion c WHERE c.estado = 'convertida' AND EXISTS (SELECT 1 FROM ven_documento d WHERE d.origen_tipo = 'ven.cotizacion' AND d.origen_id = c.id)"),
        ("cotización perdida", 4, "SELECT COUNT(*) FROM ven_cotizacion WHERE estado = 'perdida'"),
        ("cotización vencida", 7, "SELECT COUNT(*) FROM ven_cotizacion WHERE estado = 'vencida'"),
        ("requisición atendida por una orden", 1, "SELECT COUNT(*) FROM com_orden_linea l JOIN com_orden o ON o.id = l.orden_id WHERE o.estado <> 'cancelada' AND l.requisicion_linea_id IS NOT NULL"),
        ("requisición rechazada", 4, "SELECT COUNT(*) FROM com_requisicion WHERE estado_accion = 'rechazada'"),
        ("cotizaciones de proveedor comparables (dos o más de una requisición)", 1, "SELECT COUNT(*) FROM (SELECT requisicion_id FROM com_cotizacion_proveedor WHERE requisicion_id IS NOT NULL GROUP BY requisicion_id HAVING COUNT(*) >= 2) x"),
        ("orden de compra autorizada por encima del límite", 1, "SELECT COUNT(*) FROM com_orden WHERE autorizacion_id IS NOT NULL"),
        ("orden enviada con recepción parcial", 1, "SELECT COUNT(*) FROM com_orden o JOIN com_compra c ON c.id = o.compra_id WHERE o.estado = 'enviada' AND (c.estado = 'parcial' OR (SELECT COUNT(*) FROM com_recepcion r WHERE r.compra_id = c.id) > 1)"),
        ("orden recibida completa", 3, "SELECT COUNT(*) FROM com_orden o JOIN com_compra c ON c.id = o.compra_id WHERE c.estado = 'recibida'"),
    ];

    private static List<Tramo> RecepcionesDeOrdenes(DatosDeValidacion d) =>
    [
        .. (d.LineasDeOrden ?? []).Select(l => new Tramo("línea de orden " + l.CompraLineaId, l.Recibida > l.Ordenada || l.Recibida < 0m)),
        .. (d.RecepcionesDeOrden ?? []).Select(r =>
        {
            var neto = r.Recibida - r.Danada;
            var roto = neto == 0m ? r.CantidadMovimiento is not null : r.CantidadMovimiento != Math.Abs(neto) || r.SentidoMovimiento != Math.Sign(neto);
            return new Tramo("recepción " + r.Id, roto);
        }),
    ];

    private static List<Tramo> ConsumosDelTaller(DatosDeValidacion d) =>
    [
        .. (d.ConsumosDeTaller ?? []).Select(l => new Tramo("línea " + l.LineaId, l.Consumida != l.Entregado - l.Devuelto)),
        .. (d.EntregasDeTaller ?? []).Select(r => new Tramo(
            r.Sentido + " " + r.Id,
            r.CantidadMovimiento != r.Cantidad || r.SentidoMovimiento != (r.Sentido == "entrega" ? -1 : 1))),
    ];

    private sealed record Pertenencia(string Clave, Guid EmpresaId, Guid SucursalId);

    private sealed record Fecha(string Clave, DateTime CreadoEnUtc, DateOnly FechaLocal, bool PermiteDia0);

    private sealed record Tramo(string Clave, bool Roto);

    private static List<Pertenencia> Pertenencias(DatosDeValidacion d) =>
    [
        .. d.Documentos.Select(x => new Pertenencia("ven " + x.Folio, x.EmpresaId, x.SucursalId)),
        .. d.Pagos.Select(p => new Pertenencia("pago " + p.Id, p.EmpresaId, p.SucursalId)),
        .. d.Turnos.Select(t => new Pertenencia("turno " + t.Id, t.EmpresaId, t.SucursalId)),
        .. d.Movimientos.Select(m => new Pertenencia("mov " + m.Id, m.EmpresaId, m.SucursalId)),
    ];

    /// <summary>Las fechas que revisa RC-11. La venta compara su <c>fecha_local</c>; pagos, turnos y movimientos, la de su creación (los movimientos admiten el día 0, el de la apertura).</summary>
    private static List<Fecha> Fechas(DatosDeValidacion d)
    {
        var zona = TimeZoneInfo.FindSystemTimeZoneById(d.ZonaHoraria);
        DateOnly Local(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zona));
        return
        [
            .. d.Documentos.Select(x => new Fecha("ven " + x.Folio, x.CreadoEnUtc, x.FechaLocal, false)),
            .. d.Pagos.Select(p => new Fecha("pago " + p.Id, p.CreadoEnUtc, Local(p.CreadoEnUtc), false)),
            .. d.Turnos.Select(t => new Fecha("turno " + t.Id, t.AbiertoEnUtc, Local(t.AbiertoEnUtc), false)),
            .. d.Movimientos.Select(m => new Fecha("mov " + m.Id, m.CreadoEnUtc, Local(m.CreadoEnUtc), true)),
        ];
    }

    /// <summary>
    /// RC-12 (encargo §7, m2): rehace el esperado de cada corte vigente con los pagos y los movimientos de su turno, sin usar lo que calculó el
    /// servidor, y lo compara con lo guardado. Una diferencia fuera de tolerancia sin autorización, o un turno cerrado sin corte, también viola.
    /// </summary>
    private static List<Tramo> Cortes(DatosDeValidacion d)
    {
        var cortes = d.Cortes ?? [];
        var formas = (d.FormasDeCorte ?? []).ToLookup(f => f.CorteId);
        var movimientos = (d.MovimientosDeCaja ?? []).ToLookup(m => m.TurnoId);
        var pagos = d.Pagos.ToLookup(p => p.TurnoId);
        var turnos = d.Turnos.ToDictionary(t => t.Id);
        var tramos = new List<Tramo>();
        foreach (var corte in cortes)
        {
            if (!turnos.TryGetValue(corte.TurnoId, out var turno))
            {
                tramos.Add(new Tramo("corte sin turno " + corte.Id, true));
                continue;
            }

            var esperado = pagos[turno.Id].GroupBy(p => p.FormaPagoId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Sum(p => p.Importe - p.Cambio), StringComparer.Ordinal);
            var caja = movimientos[turno.Id].ToList();
            esperado[d.ClaveDeEfectivo] = esperado.GetValueOrDefault(d.ClaveDeEfectivo) + turno.FondoInicial
                + caja.Where(m => m.Tipo == "entrada").Sum(m => m.Importe) - caja.Where(m => m.Tipo is "salida" or "retiro").Sum(m => m.Importe);
            var renglones = formas[corte.Id].ToDictionary(f => f.FormaPagoId, StringComparer.Ordinal);
            var claves = esperado.Where(kv => kv.Value != 0m).Select(kv => kv.Key).Union(renglones.Keys, StringComparer.Ordinal);
            var roto = false;
            var diferencias = new List<decimal>();
            foreach (var clave in claves)
            {
                var r = renglones.GetValueOrDefault(clave);
                var calculado = esperado.GetValueOrDefault(clave);
                var declarado = r?.Declarado ?? 0m;
                roto |= r is null || r.Esperado != calculado || r.Diferencia != declarado - calculado;
                diferencias.Add(declarado - calculado);
            }

            roto |= corte.DiferenciaTotal != diferencias.Sum();
            roto |= diferencias.Any(x => Math.Abs(x) > corte.Tolerancia) && corte.AutorizacionId is null;
            tramos.Add(new Tramo("corte " + corte.Id, roto));
        }

        var cortados = cortes.Select(k => k.TurnoId).ToHashSet();
        tramos.AddRange(d.Turnos.Where(t => t.Estado == "cerrado" && !cortados.Contains(t.Id)).Select(t => new Tramo("turno sin corte " + t.Id, true)));
        return tramos;
    }

    private static List<Tramo> Kardex(IReadOnlyList<MovimientoV> movimientos)
    {
        var tramos = new List<Tramo>();
        foreach (var grupo in movimientos.GroupBy(m => (m.ConceptoId, m.AlmacenId)))
        {
            var acumulado = 0m;
            foreach (var m in grupo.OrderBy(m => m.Secuencia))
            {
                acumulado += m.Sentido * m.Cantidad;
                tramos.Add(new Tramo(m.Id.ToString(), acumulado != m.ExistenciaResultante));
            }
        }

        return tramos;
    }

    private sealed record ComprobacionDeCatalogos(string Muestra, bool Falla);

    /// <summary>Sin lectura de catálogos (<c>null</c>) la base no los trae: cuenta como violación, no como omisión.</summary>
    private static List<ComprobacionDeCatalogos> CatalogosSat(CatalogosSatV? c)
    {
        var porCatalogo = (c?.PorCatalogo ?? []).GroupBy(x => x.Catalogo, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Sum(x => x.Filas), StringComparer.Ordinal);
        var comprobaciones = new List<ComprobacionDeCatalogos> { new("versión vigente única", c?.VersionesVigentes != 1) };
        comprobaciones.AddRange(Plataforma.Fiscal.Aplicacion.CatalogosDelSat.Todos.Select(n => new ComprobacionDeCatalogos(n, porCatalogo.GetValueOrDefault(n) <= 0)));
        comprobaciones.Add(new("suma de filas = filas de la versión", c is null || porCatalogo.Values.Sum() != c.FilasDeLaVersion));
        return comprobaciones;
    }

    private static ResultadoDeRegla Regla<T>(string codigo, string descripcion, IReadOnlyCollection<T> filas, Func<T, bool> viola, Func<T, string> muestra)
    {
        var malas = filas.Where(viola).ToList();
        return new ResultadoDeRegla(codigo, descripcion, filas.Count, malas.Count, [.. malas.Take(MaximoDeMuestras).Select(muestra)]);
    }
}
