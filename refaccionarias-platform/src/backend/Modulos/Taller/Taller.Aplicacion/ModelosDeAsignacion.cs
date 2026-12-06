namespace Plataforma.Taller.Aplicacion;

/// <summary>Cuerpo de <c>POST /tecnicos</c> y <c>PUT /tecnicos/{id}</c> (SPEC-TAL-003 §6.1 punto 4). <c>Presentes</c> son los campos que llegaron: <c>especialidades</c> en nulo explícito la borra.</summary>
public sealed record TecnicoPeticion(Guid? UsuarioId, string? Especialidades, bool? Activo, int? Version)
{
    public IReadOnlySet<string>? Presentes { get; init; }
}

public sealed record TecnicoDto(Guid Id, ReferenciaDeTercero Usuario, string? Especialidades, bool Activo, int Version);

/// <summary>Cuerpo de <c>POST /bahias</c> y <c>PUT /bahias/{id}</c>. <c>tiposUnidad</c> nulo admite todos los tipos de unidad.</summary>
public sealed record BahiaPeticion(string? Codigo, string? Nombre, IReadOnlyList<Guid>? TiposUnidad, bool? Activa, int? Version)
{
    public IReadOnlySet<string>? Presentes { get; init; }
}

public sealed record OrdenOcupante(Guid OrdenId, string Folio);

public sealed record BahiaDto(Guid Id, string Codigo, string Nombre, IReadOnlyList<Guid>? TiposUnidad, bool Activa, IReadOnlyList<OrdenOcupante> OcupadaPor, int Version);

/// <summary>Cuerpo de <c>POST /ordenes/{id}/asignaciones</c>. <c>Version</c> es la de la orden.</summary>
public sealed record AsignarPeticion(Guid? AsignacionId, string? Papel, Guid? TecnicoId, Guid? BahiaId, Guid? ActividadId, DateTimeOffset? FechaPrometida, string? MotivoCambio, int? Version)
{
    public IReadOnlySet<string>? Presentes { get; init; }
}

public sealed record RetirarPeticion(string? Motivo);

public sealed record AsignacionDto(
    Guid Id, Guid OrdenId, string Folio, string Papel, ReferenciaDeTercero Tecnico, Guid? BahiaId, DateTimeOffset Desde, DateTimeOffset? Hasta, string? MotivoCambio, int Version);

public sealed record AdvertenciaDto(string Codigo, string Mensaje);

public sealed record AsignarRespuesta(AsignacionDto Asignacion, string EstadoOrden, IReadOnlyList<AdvertenciaDto> Advertencias, int Version);
