namespace Plataforma.Core.Contratos;

// Contrato de lectura de CORE para el reporte de excepciones (SPEC-REP-001 §2.5 y §5, IT-056, margenes y excepciones).

/// <summary>
/// Filtros de <c>excepciones</c>. <see cref="Ahora"/> decide cuáles pendientes están vencidas. <see cref="AccionesVisibles"/> son los permisos del lector: una solicitud reservada (DEC-153) solo muestra
/// valor, unidad y descripción si su acción está aquí.
/// </summary>
public sealed record FiltroDeExcepciones(
    string? Accion, string? Estado, Guid? SolicitanteId, Guid? AutorizadorId, bool SoloAutoautorizadas, DateTimeOffset Ahora, IReadOnlySet<string> AccionesVisibles);

/// <summary>Una autorización del periodo. <see cref="Estado"/> ya trae «vencida» si estaba pendiente y venció. Valor, unidad y descripción van nulos en una reservada que el lector no puede ver.</summary>
public sealed record FilaDeExcepcion(
    Guid Id, DateTimeOffset SolicitadaEn, string Accion, string? Descripcion, decimal? ValorSolicitado, string? Unidad, string? Motivo, Guid SolicitanteId, Guid? AutorizadorId, string Estado,
    DateTimeOffset? ResueltaEn, string? NotaResolucion, bool Autoautorizada);

public sealed record TotalesDeExcepciones(long Pendientes, long Aprobadas, long Rechazadas, long Vencidas, long Usadas, long Autoautorizadas);

/// <summary>Una opción: una persona (<see cref="Id"/>) o un texto, como la acción.</summary>
public sealed record OpcionDeAutorizacion(Guid? Id, string? Texto);

public interface IConsultasAutorizaciones
{
    Task<FilasDeReporte<FilaDeExcepcion, TotalesDeExcepciones>> ExcepcionesAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeExcepciones filtro, PaginaDeReporte pagina, CancellationToken cancelacion);

    /// <summary>Los valores que aparecen en el periodo para <c>solicitanteId</c>, <c>autorizadorId</c> o <c>accion</c>.</summary>
    Task<IReadOnlyList<OpcionDeAutorizacion>> OpcionesAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, string filtro, CancellationToken cancelacion);
}
