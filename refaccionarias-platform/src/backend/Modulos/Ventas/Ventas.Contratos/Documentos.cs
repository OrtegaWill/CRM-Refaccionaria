using Plataforma.Compartido;

namespace Plataforma.Ventas.Contratos;

/// <summary>Una excepción autorizada que amparó la línea (BR-VEN-007). <see cref="Heredada"/> es verdadero si vino de la cotización.</summary>
public sealed record AutorizacionDeLinea(string Accion, Guid AutorizacionId, PersonaNombrada Autorizador, bool Heredada);

/// <summary>
/// Una línea del documento tal como se vendió: todo es copia (BR-VEN-007, AC-VEN-05). <see cref="CostoUnitario"/> y <see cref="Margen"/> son nulos para quien no
/// tiene <c>cat.costo.consultar</c> (se omiten, no van en <c>null</c>): el que expone HTTP decide; este contrato es de proceso a proceso. <see cref="OrigenPrecio"/>: de dónde salió
/// <see cref="PrecioLista"/> (<c>empresa</c>, <c>sucursal</c> o nulo: líneas anteriores a IT-603, copia de otro módulo o precio convenido sin precio de lista).
/// </summary>
public sealed record LineaDeDocumento(
    Guid Id,
    Guid ConceptoId,
    string Tipo,
    string Codigo,
    string Descripcion,
    UnidadCopiada Unidad,
    decimal Cantidad,
    Guid ListaPrecioId,
    decimal PrecioLista,
    DescuentoElegido Descuento,
    decimal PrecioAplicado,
    decimal Base,
    IReadOnlyList<ImpuestoCalculado> Impuestos,
    decimal Importe,
    decimal? CostoUnitario,
    decimal? Margen,
    Guid? AlmacenId,
    bool SurtidaPorOrigen,
    decimal CantidadDevuelta,
    IReadOnlyList<AutorizacionDeLinea> Autorizaciones,
    string? OrigenPrecio = null);

/// <summary>La cancelación de un documento (SPEC-VEN-003 duda T10).</summary>
public sealed record CancelacionDeDocumento(Guid Id, string Motivo, DateTimeOffset CanceladoEn);

/// <summary>Lo devuelto de un documento: el importe acumulado y si todas las líneas quedaron devueltas por completo.</summary>
public sealed record DevueltoDeDocumento(decimal Importe, bool Total);

/// <summary>La unidad del cliente guardada en el documento: la copia de cuando se vendió (SPEC-VEN-004; BR-VEN-007), no la unidad viva de TER.</summary>
public sealed record UnidadDelDocumento(Guid Id, string Identificador, string Descripcion);

/// <summary>
/// El documento de venta completo (<c>DocumentoVentaDetalle</c>). <see cref="Estado"/> es <c>confirmado</c> o <c>cancelado</c>; «pendiente de cobro» y «pagado» se derivan del saldo.
/// <see cref="Clase"/> es <c>principal</c> o <c>complementario</c>. Los pagos no viajan aquí: son de POS. <see cref="Unidad"/> es nula sin unidad (IT-598).
/// </summary>
public sealed record DocumentoVentaDetalle(
    Guid Id,
    string Folio,
    string Estado,
    string Clase,
    OrigenDeDocumento? Origen,
    PersonaNombrada Cliente,
    PersonaNombrada Vendedor,
    Guid? TurnoId,
    string Moneda,
    bool PreciosConImpuesto,
    decimal Subtotal,
    decimal DescuentoTotal,
    decimal Impuestos,
    decimal Total,
    bool ACredito,
    decimal ImporteACredito,
    decimal SaldoPorPagar,
    IReadOnlyList<LineaDeDocumento> Lineas,
    CancelacionDeDocumento? Cancelacion,
    DevueltoDeDocumento Devuelto,
    int Version,
    DateTimeOffset CreadoEn,
    UnidadDelDocumento? Unidad = null);

/// <summary>
/// Filtros de los documentos pendientes de cobro. <see cref="CapturadoPor"/> lo usa el corte de caja para su advertencia. <see cref="Desde"/> y <see cref="Hasta"/> son instantes;
/// <see cref="DiaDesde"/> y <see cref="DiaHasta"/>, días completos en la zona de la sucursal; todos incluidos.
/// </summary>
public sealed record FiltroDePendientes(
    string? Q, Guid? ClienteId, DateTimeOffset? Desde, DateTimeOffset? Hasta, Guid? CapturadoPor, DateOnly? DiaDesde = null, DateOnly? DiaHasta = null);

/// <summary>Un documento <c>confirmado</c>, sin crédito y con saldo mayor que cero, de lo más antiguo a lo más reciente.</summary>
public sealed record PendienteDeCobro(
    Guid DocumentoId, string Folio, PersonaNombrada Cliente, decimal Total, decimal SaldoPorPagar, DateTimeOffset CreadoEn, PersonaNombrada Vendedor, string? OrigenTipo);

/// <summary>
/// Lectura de documentos para POS (comprobante y lista de pendientes de cobro). Solo lectura: sin transacción propia ni bloqueos, se puede repetir sin efecto.
/// Un documento de otra sucursal o empresa es nulo (el llamador responde 404).
/// </summary>
public interface IConsultaDeDocumentos
{
    Task<DocumentoVentaDetalle?> ObtenerAsync(Guid documentoId, CancellationToken cancelacion);

    Task<PaginaDe<PendienteDeCobro>> PendientesDeCobroAsync(FiltroDePendientes filtros, int pagina, int tamano, CancellationToken cancelacion);

    /// <summary>
    /// Cuántos documentos pendientes de cobro capturó cada una de esas personas, en la empresa y la sucursal de la sesión, con una sola consulta (IT-376). Mismo
    /// criterio que <see cref="PendientesDeCobroAsync"/> filtrado por <c>CapturadoPor</c>; quien no tiene ninguno no aparece. Solo conteos, sin dinero.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, int>> ContarPendientesDeCobroAsync(IReadOnlyCollection<Guid> capturadosPor, CancellationToken cancelacion);
}

/// <summary>Lo que quedó del documento al aplicar un pago.</summary>
public sealed record PagoAplicado(decimal SaldoPorPagar, bool Pagado);

/// <summary>Lo que quedó del documento al revertir un pago.</summary>
public sealed record PagoRevertido(decimal SaldoPorPagar, decimal PagadoNeto);

/// <summary>
/// El saldo del documento de venta, que mueve POS (SPEC-VEN-001 §6.1 y SPEC-VEN-003 §5.1). <b>Dueño de la transacción:</b> POS; estos métodos participan de ella y
/// no guardan tabla de pagos (la idempotencia es por <c>pagoId</c>, que viene del pago de POS). <b>Qué se reintenta:</b> repetir con el mismo <c>pagoId</c> devuelve el
/// mismo resultado sin volver a restar. Bloquean la fila del documento (<c>FOR UPDATE</c>); un 1205/1213 lo reintenta POS repitiendo todo el cobro. No llaman a INV
/// (un cobro no mueve inventario, regla dura 10).
/// </summary>
public interface IPagosDeDocumento
{
    /// <summary>Exige <c>confirmado</c> y <c>importe ≤ saldo</c>; resta del saldo y sube <c>version</c>. Con saldo en cero publica <c>ven.documento.pagado</c>. Errores: <c>core.no_existe</c>, <c>ven.documento.cancelado</c>, <c>ven.documento.sin_saldo</c> (con <c>saldoPorPagar</c> al nivel del error), <c>ven.documento.pago_excede_saldo</c>.</summary>
    Task<Resultado<PagoAplicado>> AplicarAsync(Guid documentoId, Guid pagoId, decimal importe, CancellationToken cancelacion);

    /// <summary>Resta lo reembolsado del pagado neto de un documento ya bloqueado por la operación en curso. Solo la usan «Cancelar» y «Devolver». Idempotente por <paramref name="pagoId"/>.</summary>
    Task<Resultado<PagoRevertido>> RevertirAsync(Guid documentoId, Guid pagoId, decimal importe, CancellationToken cancelacion);
}
