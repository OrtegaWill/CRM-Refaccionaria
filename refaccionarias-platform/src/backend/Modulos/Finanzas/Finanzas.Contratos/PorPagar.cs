using Plataforma.Compartido;

namespace Plataforma.Finanzas.Contratos;

// Contrato en proceso de documentos por pagar (SPEC-FIN-002 §5.1). Congelado en IT-394 (L5): COM lo usa desde su documento del proveedor (SPEC-COM-002) dentro de su transaccion.
// COM es el dueno de la transaccion; FIN nunca abre ni cierra una y nunca llama a COM. Un bloqueo mutuo (1213) o una espera agotada (1205) suben como excepcion y los reintenta el dueno.
// Todo es idempotente por origen. Solo MXN (DEC-116, DN-23). Un importe lleva dos decimales como maximo.

/// <summary>El documento por pagar que nace del documento del proveedor, con su saldo (igual al importe al nacer; si ya existia, el vigente).</summary>
public sealed record DocumentoPorPagarRegistrado(Guid DocumentoPorPagarId, decimal Saldo);

/// <summary>El saldo a favor de proveedor que nace de una nota de credito por devolucion.</summary>
public sealed record SaldoFavorProveedorRegistrado(Guid SaldoFavorId);

/// <summary>Resultado de <see cref="IPorPagar.CancelarAsync"/>. Repetir una cancelacion ya hecha devuelve <c>true</c>.</summary>
public sealed record PorPagarCancelado(bool Cancelado);

/// <summary>Lectura de un documento por pagar o de un saldo a favor de proveedor. <see cref="Estado"/>: documento <c>abierto</c>, <c>saldado</c>, <c>cancelado</c>; saldo a favor <c>vigente</c>, <c>agotado</c>, <c>cancelado</c>.</summary>
public sealed record PorPagarConsultado(Guid Id, decimal Importe, decimal Saldo, string Estado);

/// <summary>Documentos por pagar y saldos a favor de proveedor, para COM (SPEC-FIN-002 §5.1).</summary>
public interface IPorPagar
{
    /// <summary>
    /// Toma el candado del proveedor, valida que sea un proveedor activo (TER) y crea el documento <c>abierto</c> en la sucursal de la sesion. Idempotente por <paramref name="origen"/>:
    /// el mismo origen con los mismos datos devuelve el documento; con datos distintos, <c>fin.por_pagar.origen_con_datos_distintos</c>.
    /// Errores: <c>fin.por_pagar.proveedor_no_valido</c>; <c>core.datos_invalidos</c> (importe &lt;= 0 o con mas de dos decimales, <paramref name="vence"/> anterior a <paramref name="fechaDocumento"/>, moneda distinta de MXN, folio vacio u origen vacio).
    /// </summary>
    Task<Resultado<DocumentoPorPagarRegistrado>> RegistrarDocumentoAsync(
        Guid proveedorId, OrigenDeOperacion origen, string folioProveedor, DateOnly fechaDocumento, DateOnly vence, decimal importe, string moneda, CancellationToken cancelacion);

    /// <summary>Crea el saldo a favor del proveedor. Idempotente por <paramref name="origen"/> (mismos datos devuelve el existente; otros, <c>fin.por_pagar.origen_con_datos_distintos</c>). Errores: <c>fin.por_pagar.proveedor_no_valido</c>, <c>core.datos_invalidos</c>.</summary>
    Task<Resultado<SaldoFavorProveedorRegistrado>> RegistrarSaldoFavorAsync(Guid proveedorId, OrigenDeOperacion origen, decimal importe, CancellationToken cancelacion);

    /// <summary>
    /// Cancela el documento o el saldo a favor de ese origen solo si no tiene aplicaciones vigentes (<c>fin.por_pagar.con_aplicaciones</c>). Documento: aplicacion <c>cancelacion</c> por todo el saldo;
    /// saldo a favor: se marca cancelado y su saldo queda en cero, sin borrar. Sin documento ni saldo de ese origen: <c>core.no_existe</c>.
    /// </summary>
    Task<Resultado<PorPagarCancelado>> CancelarAsync(OrigenDeOperacion origen, CancellationToken cancelacion);

    /// <summary>Lectura sin bloqueo; nulo si no hay documento ni saldo a favor de ese origen en la empresa.</summary>
    Task<PorPagarConsultado?> ConsultarAsync(OrigenDeOperacion origen, CancellationToken cancelacion);
}
