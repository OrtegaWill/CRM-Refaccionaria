using System.Text.Json.Serialization;

namespace Plataforma.Taller.Aplicacion;

// ---------- Autorización del cliente (SPEC-TAL-002 §6.1 punto 4, «Autorizar»; IT-519, OC-11). Ninguna petición acepta empresa ni sucursal: salen de la sesión. ----------

/// <summary>
/// Cuerpo de «Registrar autorización». <c>autorizacionId</c> es de este registro (lo genera la terminal), no una autorización de CORE. <c>corrigeId</c> y <c>motivoCorreccion</c> son de la
/// corrección (OC-13): la vigente de esa versión y por qué se corrige.
/// </summary>
public sealed record RegistrarAutorizacionPeticion(
    Guid? AutorizacionId, int? PresupuestoVersion, string? PresupuestoHuella, string? Resultado, IReadOnlyList<Guid>? LineasAutorizadas, IReadOnlyList<Guid>? LineasRechazadas,
    string? Autorizo, string? Medio, Guid? EvidenciaArchivoId, string? Observaciones, Guid? CorrigeId, string? MotivoCorreccion, int? Version);

/// <summary>Una línea de la autorización: la decisión por línea completa (E2) y la copia de la versión que se autorizó.</summary>
public sealed record AutorizacionLineaDto(Guid LineaId, Guid PresupuestoLineaId, string Decision, decimal CantidadAutorizada);

/// <summary>Una autorización del cliente, tal como se guardó (solo inserción). <c>totalAutorizado</c> se omite sin <c>tal.importe.consultar</c>; en un rechazo es 0.00.</summary>
public sealed record AutorizacionClienteDto(
    Guid Id,
    Guid PresupuestoId,
    int PresupuestoVersion,
    string PresupuestoHuella,
    string Resultado,
    string AutorizoNombre,
    string Medio,
    Guid? EvidenciaArchivoId,
    string? Observaciones,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? TotalAutorizado,
    Guid? CorrigeId,
    string? MotivoCorreccion,
    Guid RegistroId,
    DateTimeOffset AutorizadaEn,
    IReadOnlyList<AutorizacionLineaDto> Lineas);

/// <summary>Cómo quedó una línea: estado y cantidades de surtido (<c>reservada</c> y <c>porSurtir</c> salen de INV; sin INV, cero).</summary>
public sealed record LineaAutorizadaDto(Guid LineaId, string Estado, decimal Autorizada, decimal NoRequerida, decimal Reservada, decimal PorSurtir);

/// <summary>Respuesta 201 de «Registrar autorización». <c>totalAutorizado</c> se omite sin <c>tal.importe.consultar</c>. <c>advertencias</c>: el cargo por diagnóstico sin configurar.</summary>
public sealed record AutorizacionRespuesta(
    AutorizacionClienteDto Autorizacion,
    string OrdenEstado,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? TotalAutorizado,
    IReadOnlyList<LineaAutorizadaDto> Lineas,
    IReadOnlyList<AdvertenciaDto> Advertencias,
    int Version);

/// <summary>Cuerpo de «Calcular» una versión: las líneas que el cliente va eligiendo (identificadores de la línea de la orden).</summary>
public sealed record CalcularVersionPeticion(IReadOnlyList<Guid>? Lineas);

/// <summary>El total de lo elegido, calculado por VEN con la copia firme de la versión: la pantalla no suma (L27).</summary>
public sealed record CalculoDeVersionDto(
    int Version, IReadOnlyList<Guid> Lineas, string Moneda, bool PreciosConImpuesto, decimal Subtotal, decimal DescuentoTotal, decimal Impuestos, decimal Total);
