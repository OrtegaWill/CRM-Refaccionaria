namespace Plataforma.Taller.Aplicacion;

// Actividades del trabajo, tramos, incidencias y terminar el trabajo (SPEC-TAL-003 §6.1 puntos 4 y 8; IT-530, OC-15). Sin precios ni costos.

public sealed record CrearActividadPeticion(Guid? ActividadId, string? Clase, Guid? LineaId, string? Descripcion, Guid? TecnicoId, int? TiempoEstimadoMin);

public sealed record MotivoDeActividadPeticion(string? Motivo);

public sealed record TerminarActividadPeticion(string? Observaciones, IReadOnlyList<Guid>? ArchivoIds, bool? LineaRealizada);

public sealed record CorregirTramoPeticion(DateTimeOffset? Inicio, DateTimeOffset? Fin, string? Motivo, int? Version);

public sealed record IncidenciaPeticion(Guid? ActividadId, string? Descripcion, IReadOnlyList<Guid>? ArchivoIds);

public sealed record TerminarTrabajoPeticion(int? Version);

public sealed record CancelarLineaPeticion(string? Motivo, int? Version);

public sealed record TramoDto(Guid Id, DateTimeOffset Inicio, DateTimeOffset? Fin, string? MotivoPausa, string? Corregido, int Version);

public sealed record ActividadDto(
    Guid Id, Guid OrdenId, Guid? LineaId, string Clase, string Descripcion, ReferenciaDeTercero Tecnico, string Estado, int? TiempoEstimadoMin, DateTimeOffset? Inicio, DateTimeOffset? Fin,
    int MinutosReales, DateTimeOffset? TramoAbiertoDesde, string? Observaciones, IReadOnlyList<Guid> ArchivoIds, string? MotivoCancelacion, IReadOnlyList<TramoDto> Tramos, int Version);

/// <summary>Respuesta de crear y de cada acción: la actividad, el estado de la orden (camelCase) y su versión nueva.</summary>
public sealed record ActividadRespuesta(ActividadDto Actividad, string EstadoOrden, int Version);

/// <summary>Una fila de «Mis trabajos»: la actividad y lo de su orden que necesita el mecánico, sin precios ni datos del cliente.</summary>
public sealed record MiActividadDto(
    Guid Id, Guid OrdenId, string Folio, UnidadDeSurtido Unidad, string Clase, string Descripcion, string Estado, string EstadoOrden, DateTimeOffset? FechaPrometida, int? TiempoEstimadoMin,
    int MinutosReales, DateTimeOffset? TramoAbiertoDesde, int RefaccionesPendientes, int Version);

public sealed record LineaTerminadaDto(Guid LineaId, string Estado);

public sealed record TerminarTrabajoRespuesta(IReadOnlyList<LineaTerminadaDto> Lineas, string EstadoOrden, int Version);

public sealed record CancelarLineaRespuesta(Guid LineaId, string Estado, string? MotivoCancelacion, string EstadoOrden, int Version);
