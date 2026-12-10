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

/// <summary>Filtros de las consultas de traspasos entre sucursales (SPEC-REP-002 §5.2). <see cref="Estado"/> es un estado del traspaso de origen; <see cref="SucursalDestinoId"/> y <see cref="ConceptoId"/> acotan por el otro extremo y por producto.</summary>
public sealed record FiltroDeTraspasosParaReporte(string? Estado = null, Guid? SucursalDestinoId = null, Guid? ConceptoId = null);

/// <summary>
/// Un traspaso entre sucursales visto desde la sucursal de origen del alcance. <c>Enviado</c>, <c>Recibido</c> y <c>Danado</c> suman sus líneas; <c>Diferencia</c> es enviado menos recibido en buen estado (incluye lo dañado,
/// como el ajuste de cierre). <c>DiasEnTransito</c> son los días completos desde el envío hasta <c>ahora</c>, solo si el traspaso fue enviado y no está cerrado; si no, nulo.
/// </summary>
public sealed record FilaDeTraspaso(
    Guid Id, Guid SucursalOrigenId, Guid SucursalDestinoId, string Folio, string Estado, DateTimeOffset? EnviadoEn, DateTimeOffset? CerradoEn, decimal Enviado, decimal Recibido, decimal Danado, decimal Diferencia, int? DiasEnTransito);

/// <summary>Lo que está en tránsito hacia una sucursal (la propia del alcance, destino) por producto: derivado de lo enviado menos lo recibido y dañado de los traspasos no cerrados (BR-INV-002), más <c>inv_saldo.en_transito</c> de los traspasos entre almacenes de la misma sucursal.</summary>
public sealed record FilaEnTransito(Guid SucursalDestinoId, Guid ConceptoId, decimal EnTransito);

/// <summary>
/// Faltante y daño de una línea de un traspaso cerrado, con su ajuste. <c>Faltante</c> es lo que ni llegó ni se dañó (enviado − recibido − dañado). <c>CostoEnvio</c> (costo unitario con que salió) va nulo si el alcance no trae costo.
/// <c>AjusteId</c>, <c>AjusteFolio</c> y <c>AjusteEstado</c> van nulos si el cierre no creó ajuste.
/// </summary>
public sealed record FilaDeDiferenciaDeTraspaso(
    Guid TraspasoId, string Folio, Guid SucursalOrigenId, Guid SucursalDestinoId, Guid ConceptoId, decimal Enviado, decimal Recibido, decimal Danado, decimal Faltante, decimal? CostoEnvio,
    Guid? AjusteId, string? AjusteFolio, string? AjusteEstado, DateTimeOffset CerradoEn);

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

    /// <summary>Traspasos entre sucursales enviados por las sucursales del alcance (origen), con <c>EnviadoEn</c> dentro del periodo o, con <paramref name="periodo"/> nulo, todos. <paramref name="ahora"/> da los días en tránsito. Orden: envío y folio.</summary>
    Task<IReadOnlyList<FilaDeTraspaso>> TraspasosAsync(AlcanceDeReporte alcance, FiltroDeTraspasosParaReporte filtro, PeriodoDeReporte? periodo, DateTimeOffset ahora, CancellationToken cancelacion);

    /// <summary>En tránsito al momento hacia las sucursales del alcance, por producto. Solo filas con tránsito mayor que cero.</summary>
    Task<IReadOnlyList<FilaEnTransito>> EnTransitoAsync(AlcanceDeReporte alcance, FiltroDeTraspasosParaReporte filtro, CancellationToken cancelacion);

    /// <summary>Faltantes y daños de los traspasos entre sucursales de origen en el alcance, cerrados dentro del periodo (<c>CerradoEn</c>), una fila por línea con diferencia.</summary>
    Task<IReadOnlyList<FilaDeDiferenciaDeTraspaso>> DiferenciasDeTraspasoAsync(AlcanceDeReporte alcance, FiltroDeTraspasosParaReporte filtro, PeriodoDeReporte periodo, CancellationToken cancelacion);
}
