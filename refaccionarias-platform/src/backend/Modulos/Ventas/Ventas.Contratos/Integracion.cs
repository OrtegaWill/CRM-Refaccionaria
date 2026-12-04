namespace Plataforma.Ventas.Contratos;

// Contratos de solo lectura para que otro módulo lea ventas, devoluciones y pagos recibidos (SPEC-FIS-001 §6.1, punto 7, C1 y C2). Son neutros y aditivos. No usan la sesión:
// la empresa y la sucursal son datos, como en AlcanceDeReporte, y quien llama responde de su alcance. Un dato de otra empresa o de otra sucursal no existe.
// Los importes son los guardados: seis decimales en las líneas del documento y sus impuestos; centavos en las líneas devueltas y sus impuestos.

/// <summary>
/// Un documento de venta completo, la fecha local en que cayó y lo que se cubrió con saldo a favor y con anticipos. <see cref="LineaDeDocumento.CostoUnitario"/> y
/// <see cref="LineaDeDocumento.Margen"/> van siempre nulos: sin sesión no hay permiso de costo que comprobar.
/// </summary>
public sealed record DocumentoParaIntegracion(DocumentoVentaDetalle Documento, DateOnly FechaLocal, decimal ImporteSaldoFavor, decimal ImporteAnticipos);

/// <summary>Lo devuelto de una línea del documento en una devolución. <see cref="LineaId"/> es la línea de la venta.</summary>
public sealed record LineaDevueltaDeDocumento(Guid LineaId, decimal Cantidad, decimal Importe, decimal Base, IReadOnlyList<ImpuestoCalculado> Impuestos);

/// <summary>Una devolución guardada: lo reembolsado, lo que fue a saldo a favor, lo que redujo el crédito y lo que redujo el saldo aún por pagar.</summary>
public sealed record DevolucionDeDocumento(
    Guid Id, string Folio, Guid DocumentoId, decimal Importe, decimal Reembolsado, decimal ASaldoFavor, decimal ACredito,
    decimal ASaldoPendiente, IReadOnlyList<LineaDevueltaDeDocumento> Lineas, DateTimeOffset CreadoEn);

/// <summary>Lectura de documentos y devoluciones de una sucursal. Solo lectura: sin transacción propia ni bloqueos.</summary>
public interface IDocumentosParaIntegracion
{
    /// <summary>Nulo si el documento no existe en esa empresa y sucursal.</summary>
    Task<DocumentoParaIntegracion?> ObtenerAsync(Guid empresaId, Guid sucursalId, Guid documentoId, CancellationToken cancelacion);

    /// <summary>
    /// Los documentos con fecha local entre <paramref name="desde"/> y <paramref name="hasta"/>, incluidas las dos, en orden (FechaLocal, Id), incluidos los cancelados con su estado.
    /// <paramref name="despuesDe"/> es el identificador del último recibido; si no es de esa sucursal, no se devuelve nada.
    /// </summary>
    Task<IReadOnlyList<DocumentoParaIntegracion>> PorFechaLocalAsync(
        Guid empresaId, Guid sucursalId, DateOnly desde, DateOnly hasta, Guid? despuesDe, int tomar, CancellationToken cancelacion);

    /// <summary>Todas las devoluciones de esos documentos, de la más antigua a la más reciente.</summary>
    Task<IReadOnlyList<DevolucionDeDocumento>> DevolucionesAsync(
        Guid empresaId, Guid sucursalId, IReadOnlyCollection<Guid> documentoIds, CancellationToken cancelacion);

    /// <summary>
    /// Las devoluciones registradas desde <paramref name="desde"/> (incluido), en orden (CreadoEn, Id). <paramref name="despuesDe"/> es el identificador de la última recibida;
    /// si no es de esa sucursal, no se devuelve nada.
    /// </summary>
    Task<IReadOnlyList<DevolucionDeDocumento>> DevolucionesDesdeAsync(
        Guid empresaId, Guid sucursalId, DateTimeOffset desde, Guid? despuesDe, int tomar, CancellationToken cancelacion);
}

/// <summary>Un pago recibido de un documento. <see cref="ImporteNeto"/> es el importe entregado menos el cambio.</summary>
public sealed record PagoRecibidoDeDocumento(Guid DocumentoId, string FormaPagoId, decimal ImporteNeto);

/// <summary>
/// Con qué formas de pago se cobraron unos documentos. VEN publica el puerto y no lo implementa ni lo llama: lo implementa quien cobra. Un renglón por pago recibido; lo
/// devuelto después no se resta ni aparece. Lo cubierto con saldo a favor o anticipos no es un pago: va en <see cref="DocumentoParaIntegracion"/>.
/// </summary>
public interface IPagosRecibidosDeDocumento
{
    Task<IReadOnlyList<PagoRecibidoDeDocumento>> PorDocumentosAsync(
        Guid empresaId, Guid sucursalId, IReadOnlyCollection<Guid> documentoIds, CancellationToken cancelacion);
}
