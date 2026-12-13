namespace Plataforma.Taller.Aplicacion;

// Control de calidad y regreso a trabajo (SPEC-TAL-004 §6.1 punto 4; IT-536, OC-17).

public sealed record PruebaDeCalidadPeticion(string? Descripcion, string? Resultado, string? Medicion, string? Nota);

public sealed record RetrabajoPeticion(Guid? ActividadId, Guid? LineaId, string? Descripcion, Guid? TecnicoId);

/// <summary>El control completo en un envío: no hay borrador en el servidor.</summary>
public sealed record ControlCalidadPeticion(
    Guid? ControlId, string? Resultado, Guid? ListaId, IReadOnlyList<RespuestaPeticion>? Respuestas, IReadOnlyList<PruebaDeCalidadPeticion>? Pruebas, string? Motivo, string? Observaciones,
    IReadOnlyList<RetrabajoPeticion>? Retrabajos, int? Version);

public sealed record ControlCalidadRespuesta(Guid ControlId, int Ronda, string Resultado, string EstadoOrden, IReadOnlyList<string> Acciones, int Version);

public sealed record PruebaDeCalidadDto(int Numero, string Descripcion, string Resultado, string? Medicion, string? Nota);

public sealed record RetrabajoDto(Guid ActividadId, Guid? LineaId, string Descripcion, ReferenciaDeTercero Tecnico, string Estado);

public sealed record ControlCalidadDto(
    Guid ControlId, int Ronda, string Resultado, Guid? ListaId, string? Motivo, string? Observaciones, ReferenciaDeTercero Reviso, bool RevisionIndependiente, DateTimeOffset Momento,
    IReadOnlyList<RespuestaGuardadaDto> Respuestas, IReadOnlyList<PruebaDeCalidadDto> Pruebas, IReadOnlyList<RetrabajoDto> Retrabajos);
