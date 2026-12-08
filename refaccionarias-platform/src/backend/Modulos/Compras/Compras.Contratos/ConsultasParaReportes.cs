using Plataforma.Core.Contratos;

namespace Plataforma.Compras.Contratos;

// Contrato de lectura que COM publica para REP (SPEC-REP-002 §5.1 y §6.2). COM devuelve cifras por proveedor, concepto y almacén sin nombres de catálogo ni de terceros: REP los cruza con CAT y TER
// (marca, nombre) y pagina. El alcance llega como dato: COM no lee la sesión. Con AlcanceDeReporte.ConCosto en falso COM no lee ni devuelve importes (CP-REP-61): los campos de importe van nulos.

/// <summary>Filtros que COM sí entiende; la marca la resuelve REP con CAT.</summary>
public sealed record FiltroDeComprasParaReporte(Guid? ProveedorId = null, Guid? ConceptoId = null, Guid? AlmacenId = null);

/// <summary>Compras netas de un proveedor, concepto y almacén en el periodo: recepciones (con sus correcciones, en negativo) menos devoluciones a proveedor. <c>Importe</c> es nulo sin costo.</summary>
public sealed record FilaDeCompraPorProveedor(
    Guid SucursalId, Guid ProveedorId, Guid ConceptoId, Guid AlmacenId, decimal CantidadRecibida, decimal CantidadDevuelta, decimal? ImporteRecibido, decimal? ImporteDevuelto, decimal? Importe);

/// <summary>Una línea de una orden enviada con lo que falta recibir. <c>DiasDeAtraso</c> es cero sin fecha esperada o si no ha vencido.</summary>
public sealed record FilaPendienteDeRecibir(
    Guid SucursalId, Guid OrdenId, string Folio, Guid ProveedorId, Guid LineaId, Guid ConceptoId, Guid? AlmacenId, decimal Ordenada, decimal Recibida, decimal Pendiente, DateOnly? FechaEsperada, int DiasDeAtraso);

/// <summary>Un documento abierto: <c>Tipo</c> es <c>requisicion</c> o <c>orden</c>; <c>Estado</c> es el derivado (requisición) o el de la orden. <c>Importe</c> solo de órdenes y nulo sin costo.</summary>
public sealed record FilaAbierta(Guid SucursalId, string Tipo, Guid Id, string Folio, string Estado, Guid? ProveedorId, DateTimeOffset Creado, int AntiguedadEnDias, decimal? Importe);

public interface IConsultasCompras
{
    /// <summary>Recepciones confirmadas y devoluciones del periodo (por su fecha de creación). Las cantidades salen siempre; los importes, solo con <c>ConCosto</c>.</summary>
    Task<IReadOnlyList<FilaDeCompraPorProveedor>> ComprasPorProveedorAsync(AlcanceDeReporte alcance, FiltroDeComprasParaReporte filtro, PeriodoDeReporte periodo, CancellationToken cancelacion);

    /// <summary>Líneas de órdenes en estado <c>enviada</c> con cantidad ordenada mayor que la recibida, al momento. <paramref name="hoy"/> es la fecha local de la sucursal. Una orden cancelada o cerrada no cuenta.</summary>
    Task<IReadOnlyList<FilaPendienteDeRecibir>> PendientesDeRecibirAsync(AlcanceDeReporte alcance, FiltroDeComprasParaReporte filtro, DateOnly hoy, CancellationToken cancelacion);

    /// <summary>Requisiciones <c>registrada</c> o <c>enAtencion</c> y órdenes <c>borrador</c>, <c>autorizada</c> o <c>enviada</c>, al momento. <paramref name="ahora"/> da la antigüedad en días.</summary>
    Task<IReadOnlyList<FilaAbierta>> OrdenesAbiertasAsync(AlcanceDeReporte alcance, DateTimeOffset ahora, CancellationToken cancelacion);
}
