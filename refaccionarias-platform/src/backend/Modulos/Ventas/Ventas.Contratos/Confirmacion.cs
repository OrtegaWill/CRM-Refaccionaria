using Plataforma.Compartido;

namespace Plataforma.Ventas.Contratos;

/// <summary>La única decisión de faltante que viaja en la petición (DEC-137 punto 2): «vender lo disponible» y «quitar» cambian la cantidad o la línea en la pantalla.</summary>
public enum DecisionDeFaltante
{
    AutorizarNegativo,
}

/// <summary>Una línea a confirmar. La terminal genera <see cref="LineaId"/> (UUID versión 7); un identificador repetido es <c>core.datos_invalidos</c>.</summary>
public sealed record LineaDeVenta(
    Guid LineaId, Guid ConceptoId, decimal Cantidad, Guid? AlmacenId, decimal? PrecioManual, decimal? DescuentoManual, DecisionDeFaltante? Faltante, Guid? CotizacionLineaId);

/// <summary>
/// Lo que POS ya validó forma por forma (VEN no conoce las formas de pago): <see cref="ImportePagado"/> es la suma entregada, <see cref="ImporteEnEfectivo"/> la parte en
/// efectivo y <see cref="TurnoId"/> es opaco (sin llave foránea). Sin pagos (<c>POST /ven/documentos</c>), los tres valen cero y nulo.
/// <see cref="AutorizacionId"/> es la autorización de excepciones de la raíz (DEC-137 punto 1). <see cref="UnidadId"/> es la unidad del cliente (SPEC-VEN-004; opcional salvo que el
/// cliente la exija): VEN guarda su copia y no la hereda de la cotización de origen.
/// </summary>
public sealed record ConfirmarVentaComando(
    Guid DocumentoId,
    Guid? ClienteId,
    Guid? CotizacionId,
    IReadOnlyList<LineaDeVenta> Lineas,
    decimal TotalEsperado,
    bool ACredito,
    Guid? AutorizacionId,
    Guid? AutorizacionCreditoId,
    string? Observaciones,
    decimal ImportePagado,
    decimal ImporteEnEfectivo,
    Guid? TurnoId,
    Guid? UnidadId = null);

/// <summary>La cantidad efectivamente vendida de una línea (puede ser menor que la pedida) y su importe.</summary>
public sealed record LineaConfirmada(Guid LineaId, decimal Cantidad, decimal Importe);

/// <summary>El documento confirmado. <see cref="Estado"/> es <c>confirmado</c>; <see cref="Cambio"/> es <c>ImportePagado − Total</c> cuando no hay crédito.</summary>
public sealed record VentaConfirmada(
    Guid Id,
    string Folio,
    string Estado,
    string Moneda,
    bool PreciosConImpuesto,
    decimal Subtotal,
    decimal DescuentoTotal,
    decimal Impuestos,
    decimal Total,
    bool ACredito,
    decimal ImporteACredito,
    decimal ImportePagado,
    decimal Cambio,
    decimal SaldoPorPagar,
    IReadOnlyList<LineaConfirmada> Lineas,
    int Version);

/// <summary>
/// Confirmación del documento de venta (SPEC-VEN-001 §6.1, pasos 4 a 9). La llama POS dentro de su transacción (<c>POST /pos/ventas</c>) y VEN en la suya
/// (<c>POST /ven/documentos</c>). <b>Dueño de la transacción:</b> quien recibe la petición; este contrato nunca abre ni cierra una transacción propia y
/// todo (idempotencia, reserva, salida de inventario, documento por cobrar, folio, documento, pagos, bitácora y eventos) se confirma junto o no existe.
/// <b>Qué se reintenta:</b> la terminal con la misma clave y el mismo cuerpo; un 1205/1213 de la base lo reintenta el dueño repitiendo todo el documento.
/// Errores: los de «Confirmar» con el mismo <c>codigo</c> que en HTTP (<c>ven.documento.ya_confirmado</c>, <c>ven.calculo.desactualizado</c>, <c>BR-VEN-003</c>, <c>BR-INV-006</c>…);
/// la autorización pendiente lanza <c>RequiereAutorizacionException</c> de CORE, que el canal traduce a 428.
/// </summary>
public interface IConfirmacionVentas
{
    Task<Resultado<VentaConfirmada>> ConfirmarAsync(ConfirmarVentaComando comando, CancellationToken cancelacion);
}
