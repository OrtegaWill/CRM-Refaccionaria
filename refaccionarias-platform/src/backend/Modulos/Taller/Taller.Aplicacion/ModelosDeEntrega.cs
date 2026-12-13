using System.Text.Json.Serialization;

namespace Plataforma.Taller.Aplicacion;

// Pasar a crédito y entregar la unidad (SPEC-TAL-004 §6.1 puntos 7, 8 y 10; IT-553, OC-19a). Los importes solo viajan a quien tiene tal.importe.consultar.

/// <summary>Cuerpo de <c>POST …/pasar-a-credito</c>. <see cref="Clase"/> ausente es el principal (duda E1). <see cref="AutorizacionId"/> es la del excedente de crédito de FIN.</summary>
public sealed record PasarACreditoPeticion(string? Clase, Guid? AutorizacionId, int? Version);

/// <summary>Respuesta de <c>POST …/pasar-a-credito</c> (200). Sin permiso de importes no viaja <see cref="ImporteACredito"/>.</summary>
public sealed record PasarACreditoRespuesta(
    Guid DocumentoId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ImporteACredito,
    DateOnly Vence,
    decimal SaldoPorPagar,
    int Version);

/// <summary>Una garantía pedida para una línea: días, uso o los dos, y sus condiciones.</summary>
public sealed record GarantiaPeticion(Guid? LineaId, int? Dias, decimal? Uso, string? Condiciones);

/// <summary>Cuerpo de <c>POST …/entregar</c>.</summary>
public sealed record EntregarPeticion(
    Guid? EntregaId, decimal? LecturaUsoSalida, string? RecibioNombre, Guid? AceptacionArchivoId, string? SinAceptacionMotivo, IReadOnlyList<GarantiaPeticion>? Garantias,
    Guid? AutorizacionId, int? Version);

/// <summary>Una garantía otorgada.</summary>
public sealed record GarantiaDto(
    Guid Id, Guid LineaId, string Tipo, DateOnly Desde,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? VigenteHastaFecha,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? VigenteHastaUso,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Condiciones);

/// <summary>Respuesta de <c>POST …/entregar</c> (200) y la entrega guardada del 409. Sin permiso de importes no viaja <see cref="SaldoAlEntregar"/>.</summary>
public sealed record EntregaRespuesta(
    Guid EntregaId, string Estado, string CondicionPago,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? SaldoAlEntregar,
    IReadOnlyList<GarantiaDto> Garantias, int Version);

// Lo que la pantalla de entrega necesita antes de entregar (SPEC-TAL-004 §6.1 punto 12; ampliación del coordinador, DEC-265).

/// <summary>Un documento vigente de la orden con su estado en VEN. Sin permiso de importes no viajan <see cref="Total"/> ni <see cref="SaldoPorPagar"/>.</summary>
public sealed record DocumentoParaEntregaDto(
    Guid Id, string Clase, string Folio, string Estado, bool ACredito,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Total,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? SaldoPorPagar);

/// <summary>Lo propuesto por los parámetros <c>tal.garantia_*</c> para un tipo de línea; nulo lo vacío.</summary>
public sealed record GarantiaPropuestaDto(int? Dias, decimal? Uso);

/// <summary>
/// Respuesta de <c>GET …/entrega</c>. <see cref="CondicionPago"/> es la que se registraría ahora (o <c>documentoCancelado</c>); sin permiso de importes no viaja <see cref="Saldo"/>.
/// <see cref="LineasConGarantia"/> son las que admiten garantía (BR-TAL-015). <see cref="Entrega"/> es nula mientras la orden no se ha entregado.
/// </summary>
public sealed record EntregaPreviaRespuesta(
    string Estado, string CondicionPago,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Saldo,
    IReadOnlyList<DocumentoParaEntregaDto> Documentos, decimal? LecturaIngreso, GarantiaPropuestaDto ManoObra, GarantiaPropuestaDto Refaccion,
    IReadOnlyList<Guid> LineasConGarantia, int Version, EntregaGuardadaDto? Entrega);

/// <summary>Quién entregó la unidad.</summary>
public sealed record QuienEntregoDto(Guid Id, string Nombre);

/// <summary>
/// La entrega guardada (IT-573). Sin <c>tal.importe.consultar</c> no viaja <see cref="SaldoAlEntregar"/>; sin <c>tal.orden.consultar_todas</c> no viaja <see cref="AceptacionArchivoId"/>.
/// </summary>
public sealed record EntregaGuardadaDto(
    Guid EntregaId, DateTimeOffset Momento, QuienEntregoDto Entrego, string RecibioNombre, decimal? LecturaUsoSalida, string CondicionPago,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? SaldoAlEntregar,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AceptacionArchivoId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SinAceptacionMotivo,
    IReadOnlyList<GarantiaDto> Garantias);
