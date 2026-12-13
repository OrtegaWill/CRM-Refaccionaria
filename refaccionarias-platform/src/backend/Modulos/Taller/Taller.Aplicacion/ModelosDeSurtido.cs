namespace Plataforma.Taller.Aplicacion;

// SPEC-TAL-003 §6.1 punto 4 (IT-523, OC-12): cuerpos y respuestas de solicitar, entregar, devolver, ajustar lo requerido y pendientes de surtir. Sin precios ni costos.

public sealed record SolicitarSurtidoPeticion(IReadOnlyList<Guid>? Lineas, string? Nota);

public sealed record EntregarRefaccionPeticion(Guid? EntregaId, decimal? Cantidad, Guid? TecnicoId, Guid? AlmacenId, string? Nota);

public sealed record DevolverRefaccionPeticion(
    Guid? DevolucionId, Guid? EntregaOriginalId, decimal? Cantidad, string? Motivo, string? Condicion, bool? Reponer, Guid? TecnicoId, Guid? AlmacenDestinoId, string? Nota);

public sealed record AjustarRequeridoPeticion(decimal? CantidadNoRequerida, string? Motivo, int? Version);

/// <summary>Las cantidades de surtido de una línea y su solicitud (si la hay).</summary>
public sealed record SurtidoLineaDto(
    Guid LineaId, string Estado, decimal Autorizada, decimal Consumida, decimal NoRequerida, decimal Pendiente, decimal Reservada, decimal PorSurtir, DateTimeOffset? SolicitadaEn,
    Guid? SolicitadaPor, string? Nota);

public sealed record SolicitudSurtidoRespuesta(IReadOnlyList<SurtidoLineaDto> Lineas, string EstadoOrden, int Version);

/// <summary>Respuesta de entregar y devolver: <c>entregaId</c> es el identificador del registro (la devolución también) y <c>movimientoId</c>, el de INV (nulo sin INV).</summary>
public sealed record MovimientoDeRefaccionRespuesta(
    Guid EntregaId, Guid? MovimientoId, decimal Autorizada, decimal Consumida, decimal NoRequerida, decimal Pendiente, decimal Reservada, decimal PorSurtir, string EstadoOrden, int Version);

/// <summary>Una entrega o devolución guardada; sin costo (solo lo usa el cierre).</summary>
public sealed record EntregaRefaccionDto(
    Guid Id, Guid OrdenId, Guid LineaId, string Sentido, decimal Cantidad, Guid? AlmacenId, Guid TecnicoId, Guid AlmacenistaId, Guid? MovimientoId, Guid? EntregaOriginalId, string? Motivo,
    string? Condicion, bool Reponer, string? Nota, DateTimeOffset CreadoEn);

public sealed record AjusteRequeridoRespuesta(SurtidoLineaDto Linea, string EstadoOrden, int Version);

/// <summary>
/// Una línea de la orden para quien no ve importes (IT-557): solo identificación, cantidades y sustitución. <c>Entregada</c> es la suma de entregas; <c>Devuelta</c>, la de devoluciones.
/// Sin precios, importes ni costos: no agregar campos de dinero.
/// </summary>
public sealed record LineaSinImportesDto(
    Guid LineaId, int Numero, string Tipo, string Codigo, string Descripcion, string UnidadMedida, Guid? AlmacenId, string Estado, decimal Presupuestada, decimal Autorizada, decimal Reservada, decimal PorSurtir,
    decimal Entregada, decimal Consumida, decimal Devuelta, decimal NoRequerida, decimal Cobrada, Guid? SustituyeAId, IReadOnlyList<Guid> Sustitutas);

public sealed record UnidadDeSurtido(string Identificador, string Descripcion);

public sealed record TecnicoDeSurtido(Guid Id, string Nombre);

/// <summary>Una fila de «Pendientes de surtir»: una línea con <c>pendiente &gt; 0</c>. <c>disponible</c> es nulo sin INV o si la refacción no maneja existencias.</summary>
public sealed record SurtidoPendienteDto(
    Guid OrdenId, string Folio, string EstadoOrden, UnidadDeSurtido Unidad, TecnicoDeSurtido? TecnicoResponsable, Guid LineaId, Guid ConceptoId, string Codigo, string Descripcion,
    string UnidadMedida, Guid? AlmacenId, decimal Autorizada, decimal Consumida, decimal NoRequerida, decimal Pendiente, decimal Reservada, decimal PorSurtir, decimal? Disponible,
    DateTimeOffset? SolicitadaEn, Guid? SolicitadaPor, string? Nota);

// SPEC-TAL-003 §6.1 puntos 4 y 6 (IT-528, OC-14): sustituir y completar reservas. Solo la sustitución lleva importes, y solo a quien tiene tal.importe.consultar.

public sealed record SustituirLineaPeticion(Guid? SustitucionId, Guid? LineaNuevaId, Guid? ConceptoId, decimal? Cantidad, string? Motivo, int? Version);

/// <summary>La línea nueva de una sustitución. <c>PrecioAplicado</c> e <c>Importe</c> son nulos sin <c>tal.importe.consultar</c>.</summary>
public sealed record LineaSustitutaDto(
    Guid Id, int Numero, string Estado, Guid ConceptoId, string Codigo, string Descripcion, decimal Cantidad, decimal Autorizada, Guid PresupuestoId, Guid SustituyeAId, Guid? AlmacenId,
    decimal? PrecioAplicado, decimal? Importe);

public sealed record SustitucionRespuesta(
    Guid SustitucionId, SurtidoLineaDto LineaOriginal, LineaSustitutaDto LineaNueva, bool HeredaAutorizacion, decimal Reservada, decimal PorSurtir, string EstadoOrden, int Version);

/// <summary>Una sustitución guardada (<c>tal_sustitucion</c>), sin importes.</summary>
public sealed record SustitucionDto(Guid Id, Guid OrdenId, Guid LineaOriginalId, Guid LineaNuevaId, decimal Cantidad, string Motivo, bool Hereda, DateTimeOffset CreadoEn);

public sealed record ReservaCompletadaDto(Guid LineaId, decimal Reservada, decimal PorSurtir);

public sealed record CompletarReservasRespuesta(IReadOnlyList<ReservaCompletadaDto> Lineas, string EstadoOrden, int Version);
