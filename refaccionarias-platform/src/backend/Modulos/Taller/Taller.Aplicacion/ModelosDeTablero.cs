using System.Text.Json.Serialization;

namespace Plataforma.Taller.Aplicacion;

// Tablero, expediente de la unidad y vista única del cliente (SPEC-TAL-001 §6.1 punto 4; IT-575, OC-20). Los importes solo viajan a quien tiene tal.importe.consultar.

/// <summary>Filtros de <c>GET /tablero</c>.</summary>
public sealed record FiltroDeTablero(Guid? TecnicoId, Guid? BahiaId, bool SoloRetrasadas);

/// <summary>La unidad de una tarjeta: copia guardada en la orden.</summary>
public sealed record UnidadDeTarjeta(Guid Id, string Identificador, string Descripcion, string? Placa);

/// <summary>Bahía de la asignación vigente.</summary>
public sealed record BahiaDeTarjeta(Guid Id, string Codigo, string Nombre);

/// <summary>Una tarjeta del tablero. <see cref="Tecnico"/> es el responsable vigente o, si no hay, el de diagnóstico.</summary>
public sealed record TarjetaDeTablero(
    Guid OrdenId, string Folio, UnidadDeTarjeta Unidad, string? Vehiculo, ReferenciaDeTercero Cliente, ReferenciaDeTercero? Tecnico, BahiaDeTarjeta? Bahia, DateTimeOffset? FechaPrometida,
    int DiasEnEstado, IReadOnlyList<string> Alertas);

/// <summary>Una columna: un estado abierto, el total con los filtros y sus tarjetas (las que caben en el tope).</summary>
public sealed record ColumnaDeTablero(string Estado, int Total, IReadOnlyList<TarjetaDeTablero> Tarjetas);

/// <summary>Respuesta de <c>GET /tablero</c>.</summary>
public sealed record TableroRespuesta(DateTimeOffset GeneradoEn, bool Truncado, IReadOnlyList<ColumnaDeTablero> Columnas);

/// <summary>La unidad del expediente, según TER.</summary>
public sealed record UnidadDeExpediente(Guid Id, Guid TipoUnidadId, string Identificador, string Descripcion, string MedidaUso, decimal? LecturaUso, string Estado);

/// <summary>Un trabajo (mano de obra o concepto) autorizado o realizado.</summary>
public sealed record TrabajoDeExpediente(string Codigo, string Descripcion, decimal Cantidad, string Estado);

/// <summary>Una refacción, con lo consumido.</summary>
public sealed record RefaccionDeExpediente(string Codigo, string Descripcion, decimal Cantidad);

/// <summary>
/// Una orden del expediente. De una <c>cancelada</c> solo viajan id, folio, fecha, estado y motivo (sin cliente, trabajos ni refacciones). <see cref="TotalAutorizado"/>, solo con
/// <c>tal.importe.consultar</c>: la suma de las autorizaciones vigentes (las no corregidas).
/// </summary>
public sealed record OrdenDeExpediente(
    Guid Id, string Folio, DateTimeOffset Fecha, string Estado,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ReferenciaDeTercero? Cliente,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? MotivoIngreso,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? LecturaUso,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<TrabajoDeExpediente>? Trabajos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<RefaccionDeExpediente>? Refacciones,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? TotalAutorizado,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Motivo);

/// <summary>Las órdenes del expediente, de la más reciente a la más antigua (DEC-265 D4).</summary>
public sealed record OrdenesDeExpediente(int Total, int Pagina, int Tamano, IReadOnlyList<OrdenDeExpediente> Datos);

/// <summary>Una recomendación pendiente: hallazgo <c>recomendacion</c> y <c>abierto</c>.</summary>
public sealed record RecomendacionDeExpediente(Guid HallazgoId, Guid OrdenId, string Folio, string Descripcion, string? Gravedad, DateTimeOffset Fecha);

/// <summary>Respuesta de <c>GET /unidades/{unidadId}/expediente</c>.</summary>
public sealed record ExpedienteUnidad(
    UnidadDeExpediente Unidad, ReferenciaDeTercero PropietarioActual, OrdenesDeExpediente Ordenes, IReadOnlyList<RecomendacionDeExpediente> Recomendaciones,
    IReadOnlyList<GarantiaConsultadaDto> Garantias);
