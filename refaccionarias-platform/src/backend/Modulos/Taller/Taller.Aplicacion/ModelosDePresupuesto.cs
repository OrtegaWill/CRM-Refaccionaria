using System.Text.Json.Serialization;

namespace Plataforma.Taller.Aplicacion;

// ---------- Hallazgos (SPEC-TAL-002 §6.1 punto 4). Ninguna petición acepta empresa ni sucursal: salen de la sesión. ----------

public sealed record HallazgoPeticion(Guid? HallazgoId, string? Descripcion, string? Gravedad, string? Clase, int? Version);

public sealed record DescartarHallazgoPeticion(string? Motivo, int? Version);

public sealed record AtenderHallazgoPeticion(Guid? OrdenId);

/// <summary>Un hallazgo. No lleva importes: lo ve el mecánico.</summary>
public sealed record HallazgoDto(
    Guid Id, Guid OrdenId, int Numero, string Descripcion, string? Gravedad, string Clase, string Origen, string Estado, string? MotivoDescarte, Guid RegistroId, Guid? AtendidoOrdenId,
    DateTimeOffset CreadoEn, int Version);

/// <summary>Respuesta de las escrituras de hallazgo: el hallazgo y la versión de la orden que quedó.</summary>
public sealed record HallazgoRespuesta(HallazgoDto Hallazgo, int OrdenVersion);

// ---------- Presupuesto en borrador y sus líneas ----------

public sealed record CrearPresupuestoPeticion(Guid? PresupuestoId, bool? EsComplementario, int? Version);

/// <summary>Cuerpo de una línea del borrador (SPEC-TAL-002 §6.1 punto 4, «Líneas»). <c>tipo</c> viaja en camelCase (<c>manoObra</c>).</summary>
public sealed record LineaPeticion(
    Guid? LineaId, string? Tipo, Guid? ConceptoId, string? Descripcion, decimal? Cantidad, Guid? AlmacenId, decimal? PrecioConvenido, decimal? DescuentoManual, Guid? TecnicoId,
    int? TiempoEstimadoMin, Guid? HallazgoId, int? Version);

public sealed record UnidadDeLinea(string Clave, string Nombre);

/// <summary>Las cantidades del modelo común B y C. <c>reservada</c> y <c>porSurtir</c> salen de INV al leer y no se guardan; en una línea propuesta son cero.</summary>
public sealed record CantidadesDeLinea(decimal Presupuestada, decimal Autorizada, decimal Consumida, decimal NoRequerida, decimal Cobrada, decimal Reservada, decimal PorSurtir);

public sealed record ExistenciaDto(decimal Disponible);

public sealed record DescuentoDto(string Tipo, decimal Porcentaje, decimal Monto);

public sealed record ImpuestoDto(string Clave, string Nombre, decimal Tasa, decimal Monto);

/// <summary>
/// La línea de la orden (<c>LineaOrden</c>). Sin <c>tal.importe.consultar</c> los precios, el descuento, los impuestos y el importe se omiten (modelo común E). Nunca viaja costo ni margen.
/// </summary>
public sealed record LineaOrdenDto(
    Guid Id,
    int Numero,
    string Tipo,
    bool Libre,
    Guid ConceptoId,
    string Codigo,
    string Descripcion,
    UnidadDeLinea Unidad,
    CantidadesDeLinea Cantidades,
    string Estado,
    Guid? AlmacenId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ExistenciaDto? Existencia,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? PrecioLista,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? PrecioConvenido,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? PrecioAplicado,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DescuentoDto? Descuento,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? DescuentoManual,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ImpuestoDto>? Impuestos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Importe,
    Guid? TecnicoId,
    int? TiempoEstimadoMin,
    Guid? HallazgoId,
    string? Compatibilidad,
    IReadOnlyList<AutorizacionInternaDto> AutorizacionesInternas);

/// <summary>El presupuesto (<c>PresupuestoDetalle</c>, SPEC-TAL-002 §6.1 punto 4). En borrador no tiene vigencia, huella ni envío. Los totales se omiten sin <c>tal.importe.consultar</c>.</summary>
public sealed record PresupuestoDetalle(
    Guid Id,
    int Version,
    bool EsComplementario,
    string Estado,
    bool Vencido,
    DateOnly? VigenteHasta,
    string Moneda,
    bool PreciosConImpuesto,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Subtotal,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? DescuentoTotal,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Impuestos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Total,
    string? Observaciones,
    IReadOnlyList<LineaOrdenDto> Lineas,
    IReadOnlyList<AdvertenciaDto> Advertencias,
    string? Huella,
    DateTimeOffset? EnviadoEn,
    Guid? EnviadoPor,
    int OrdenVersion);

// ---------- Enviar, descartar y consultar versiones (SPEC-TAL-002 §6.1 punto 4; IT-508, OC-10) ----------

/// <summary>Cuerpo de «Enviar»: el total que se vio, observaciones, la autorización interna con que se reenvía (si la hay) y la versión de la orden.</summary>
public sealed record EnviarPresupuestoPeticion(decimal? TotalEsperado, string? Observaciones, Guid? AutorizacionId, int? Version);

public sealed record DescartarPresupuestoPeticion(string? Motivo, int? Version);

/// <summary>Un renglón de la lista de versiones de la orden. El total se omite sin <c>tal.importe.consultar</c>.</summary>
public sealed record PresupuestoResumen(
    Guid Id,
    int Version,
    bool EsComplementario,
    string Estado,
    bool Vencido,
    DateOnly? VigenteHasta,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Total,
    DateTimeOffset? EnviadoEn,
    Guid? EnviadoPor,
    string? MotivoDescarte);
