using Plataforma.Compartido;

namespace Plataforma.Ventas.Contratos;

/// <summary>El estado de cobro de un documento de venta, como lo ve otro módulo (SPEC-TAL-004 T4, K11).</summary>
public sealed record SaldoDeDocumentoDeVenta(Guid DocumentoId, string Folio, string Estado, decimal Total, bool ACredito, decimal SaldoPorPagar, int Version);

/// <summary>El saldo que pasó a crédito: lo que quedó a crédito, cuándo vence (FIN) y la versión nueva del documento.</summary>
public sealed record SaldoPasadoACredito(Guid DocumentoId, decimal ImporteACredito, DateOnly Vence, decimal SaldoPorPagar, int Version);

/// <summary>
/// Saldos de documentos de venta para el módulo que los originó (SPEC-TAL-004 T4, K11). Sin HTTP: lo llama el módulo de origen dentro de su propia transacción; nada abre otra.
/// <para><see cref="BloquearAsync"/> toma <c>FOR UPDATE</c> del documento (quien llama ya bloqueó lo suyo antes: orden de origen, documento). <see cref="ConsultarVariosAsync"/> no bloquea, lee todos en una consulta,
/// responde en el orden pedido sin repetidos y omite los que no existen en la sucursal.
/// <see cref="PasarSaldoACreditoAsync"/> bloquea el documento, pide a FIN el documento por cobrar por todo el saldo, fija el folio en FIN, deja el saldo en cero y publica
/// <c>ven.documento.pagado</c>. Errores: <c>core.no_existe</c>, <c>ven.documento.cancelado</c>, <c>ven.documento.sin_saldo</c>, <c>ven.credito.cliente_no_identificado</c>,
/// <c>ven.credito.modulo_no_disponible</c>, <c>core.datos_invalidos</c> (ya tiene una parte a crédito) y los de FIN (<c>fin.credito.*</c>); el 428 <c>fin.credito.autorizar_excedente</c>
/// sube como <c>RequiereAutorizacionException</c>.</para>
/// </summary>
public interface ISaldoDeDocumentos
{
    Task<SaldoDeDocumentoDeVenta?> BloquearAsync(Guid documentoId, CancellationToken cancelacion);

    Task<IReadOnlyList<SaldoDeDocumentoDeVenta>> ConsultarVariosAsync(IReadOnlyList<Guid> documentoIds, CancellationToken cancelacion);

    Task<Resultado<SaldoPasadoACredito>> PasarSaldoACreditoAsync(Guid documentoId, Guid? autorizacionCreditoId, CancellationToken cancelacion);
}
