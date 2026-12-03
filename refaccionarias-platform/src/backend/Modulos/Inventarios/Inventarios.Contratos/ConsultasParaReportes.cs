using Plataforma.Core.Contratos;

namespace Plataforma.Inventarios.Contratos;

// Contrato de lectura que INV publica para REP (SPEC-REP-001 §2.3 y §5). INV devuelve los saldos del alcance sin nombres de catálogo; REP los cruza con la clasificación de CAT, filtra,
// ordena, totaliza y pagina. El alcance llega como dato: INV no lee la sesión. Con AlcanceDeReporte.ConCosto en falso INV no lee ni devuelve costos (los campos de costo van nulos).
// A diferencia de otros contratos de reporte, aquí no se pagina en INV: REP necesita todas las filas del filtro para clasificar y totalizar (se mide con 200,000 saldos).

/// <summary>Filtros que INV sí entiende. <see cref="TipoAlmacen"/> es <c>vendible</c> o <c>no_vendible</c>.</summary>
public sealed record FiltroDeInventarioParaReporte(Guid? AlmacenId = null, string? TipoAlmacen = null, Guid? ConceptoId = null, bool IncluirCero = false);

/// <summary>Existencias al momento o a un corte. <c>Corte</c> es el instante excluido (inicio del día siguiente local): con corte, <see cref="Reservado"/>, <see cref="EnTransito"/> y <see cref="Disponible"/> no existen.</summary>
public sealed record FilaDeExistencia(
    Guid SucursalId, Guid ConceptoId, Guid AlmacenId, string Almacen, decimal Existencia, decimal? Reservado, decimal? Disponible, decimal? EnTransito, decimal? CostoPromedio, bool Negativa);

public sealed record FilaPorAgotarse(
    Guid SucursalId, Guid ConceptoId, Guid AlmacenId, string Almacen, decimal Existencia, decimal Disponible, decimal EnTransito, decimal? Minimo, decimal PuntoReorden, decimal? Maximo, decimal? Sugerido);

/// <summary>Productos con existencia que no tienen punto de reorden (para el aviso del reporte), uno por producto y sin repetirse entre almacenes: REP los clasifica con CAT para respetar categoría, marca y texto.</summary>
public sealed record ResultadoPorAgotarse(IReadOnlyList<FilaPorAgotarse> Filas, IReadOnlyList<Guid> ConceptosSinPuntoDeReorden);

public sealed record FilaSinMovimiento(
    Guid SucursalId, Guid ConceptoId, Guid AlmacenId, string Almacen, decimal Existencia, DateTimeOffset? UltimaSalida, DateTimeOffset? UltimaEntrada, decimal? CostoPromedio);

public sealed record FilaDeKardexResumido(Guid SucursalId, Guid ConceptoId, Guid AlmacenId, string Almacen, decimal Inicial, decimal Entradas, decimal Salidas, decimal Final);

public sealed record FilaDeNegativo(
    Guid Id, Guid SucursalId, Guid ConceptoId, Guid AlmacenId, string Almacen, DateTimeOffset Fecha, decimal Cantidad, decimal Regularizada, decimal Pendiente, Guid? AutorizacionId, decimal ExistenciaActual);

public sealed record FilaDeReserva(
    Guid Id, Guid SucursalId, Guid ConceptoId, Guid AlmacenId, string Almacen, DateTimeOffset Fecha, string OrigenTipo, Guid OrigenId, decimal Cantidad, decimal Consumida, decimal Pendiente,
    DateTimeOffset? VigenteHasta, bool Vencida, Guid? CreadaPor);

public sealed record OpcionDeAlmacen(Guid Id, string Nombre);

public interface IConsultasInventario
{
    /// <summary>Almacenes del alcance con movimiento en el periodo o, con <paramref name="periodo"/> nulo (reporte al momento), con saldo.</summary>
    Task<IReadOnlyList<OpcionDeAlmacen>> OpcionesDeAlmacenAsync(AlcanceDeReporte alcance, PeriodoDeReporte? periodo, CancellationToken cancelacion);

    /// <summary>Existencias al momento (<paramref name="corte"/> nulo) o al cierre del día anterior a <paramref name="corte"/> (instante excluido, ya en la zona de la sucursal por REP).</summary>
    Task<IReadOnlyList<FilaDeExistencia>> ExistenciasAsync(AlcanceDeReporte alcance, FiltroDeInventarioParaReporte filtro, DateTimeOffset? corte, CancellationToken cancelacion);

    Task<ResultadoPorAgotarse> PorAgotarseAsync(AlcanceDeReporte alcance, FiltroDeInventarioParaReporte filtro, CancellationToken cancelacion);

    /// <summary>Productos con existencia mayor que cero sin <c>salida_venta</c> ni <c>salida_consumo_orden</c> desde <paramref name="desde"/> (instante incluido).</summary>
    Task<IReadOnlyList<FilaSinMovimiento>> SinMovimientoAsync(AlcanceDeReporte alcance, FiltroDeInventarioParaReporte filtro, DateTimeOffset desde, CancellationToken cancelacion);

    Task<IReadOnlyList<FilaDeKardexResumido>> KardexResumidoAsync(AlcanceDeReporte alcance, FiltroDeInventarioParaReporte filtro, PeriodoDeReporte periodo, CancellationToken cancelacion);

    Task<IReadOnlyList<FilaDeNegativo>> NegativosAsync(AlcanceDeReporte alcance, FiltroDeInventarioParaReporte filtro, CancellationToken cancelacion);

    Task<IReadOnlyList<FilaDeReserva>> ReservasAsync(AlcanceDeReporte alcance, FiltroDeInventarioParaReporte filtro, DateTimeOffset ahora, CancellationToken cancelacion);
}
