using System.Text.Json.Serialization;

namespace Plataforma.Taller.Aplicacion;

// Reingreso de piezas después del cierre, garantías y comprobante de entrega (SPEC-TAL-004 §6.1 puntos 8, 9 y 10; IT-554, OC-19b). Sin costo; los importes, solo con tal.importe.consultar.

/// <summary>Cuerpo de <c>POST …/reingresos</c>. Motivo y condición con la lista de la devolución; sin <c>reponer</c> (siempre falso) ni <c>tecnicoId</c> (el de la entrega original, duda R1).</summary>
public sealed record ReingresarPiezaPeticion(
    Guid? ReingresoId, Guid? LineaId, Guid? EntregaOriginalId, decimal? Cantidad, string? Condicion, string? Motivo, string? Nota, Guid? AlmacenDestinoId, int? Version);

/// <summary>
/// Respuesta de <c>POST …/reingresos</c> (201). <see cref="Reingresable"/> es lo que aún puede volver (<c>consumida − cobrada + devuelta</c>); <see cref="MovimientoId"/> es nulo sin INV.
/// </summary>
public sealed record ReingresoRespuesta(
    Guid ReingresoId, Guid LineaId, Guid? MovimientoId, decimal Cantidad, decimal Consumida, decimal Cobrada, decimal Devuelta, decimal Reingresable, string EstadoOrden, int Version);

/// <summary>Una garantía en la lista de <c>GET /garantias</c>. <see cref="Activa"/> se calcula al consultar; <see cref="MotivoInactiva"/> es <c>fecha</c> o <c>uso</c> (duda R3).</summary>
public sealed record GarantiaConsultadaDto(
    Guid Id, Guid OrdenId, string Folio, Guid UnidadId, Guid LineaId, string Tipo, string Descripcion, DateOnly Desde,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? VigenteHastaFecha,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? VigenteHastaUso,
    bool Activa,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? MotivoInactiva,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Condiciones);
