using Plataforma.Compartido;

namespace Plataforma.Core.Contratos;

/// <summary>Unidad del valor solicitado y del límite de una autorización (SPEC-CORE-002 §5.1, precisión 4).</summary>
public enum UnidadDeValor
{
    Porcentaje,
    Importe,
    Cantidad,
}

/// <summary>
/// Persona que el módulo excluye de aprobar una solicitud (BR-CORE-011). Con <paramref name="SalvoAutoautorizacion"/> la admite el parámetro
/// <c>core.autorizacion.autoautorizacion_permitida</c> y queda marcada; sin él, no la aprueba nunca.
/// </summary>
public sealed record ExclusionDeAutorizador(Guid UsuarioId, bool SalvoAutoautorizacion);

/// <summary>Lo que un módulo pide cuando una operación se sale de su política (SPEC-CORE-002 §6.1, BR-CORE-004).</summary>
/// <param name="Accion">Código del permiso de autorizar de la acción, por ejemplo <c>ven.descuento.autorizar</c>.</param>
/// <param name="DocumentoTipo">Tipo del documento sobre el que se pide.</param>
/// <param name="DocumentoId">Identificador del documento.</param>
/// <param name="ValorSolicitado">Porcentaje, importe o cantidad que se pide.</param>
/// <param name="Unidad">Unidad de <paramref name="ValorSolicitado"/> y de <paramref name="LimiteUsuario"/>.</param>
/// <param name="LimiteUsuario">Lo que el solicitante puede hacer sin autorización.</param>
/// <param name="MotivoRequerido">La terminal debe capturar un motivo al resolver.</param>
/// <param name="AutorizacionId">La autorización con que se reenvía la operación original; nula en el primer intento.</param>
/// <param name="Motivo">Motivo del solicitante, si ya lo tiene.</param>
/// <param name="Descripcion">
/// Una frase para una persona que dice qué se autoriza, por ejemplo «Precio bajo el costo» (DEC-137, H1). La arma el módulo que pide y se
/// guarda al pedir: no cambia si después cambia el artículo. Sin identificadores, sin costo y sin margen. Máximo 300 caracteres.
/// </param>
/// <param name="Detalles">
/// Lo necesario para decidir sin abrir otra pantalla, en pares etiqueta y valor (artículo, lista, importe pedido…). Los ve quien pueda resolver la
/// autorización, que no necesariamente puede ver costos: nunca llevan costo ni margen. Hasta 12 pares.
/// </param>
/// <param name="ReservadoParaQuienAutoriza">
/// El valor, el límite, la descripción y los detalles son solo de quien autoriza (DEC-153, corte a ciegas): se guardan completos, pero el 428, la repetición de la
/// misma solicitud y cualquier consulta de quien la pidió sin el permiso de autorizar los omiten, y la bitácora de la solicitud no lleva el valor. Nula en las demás solicitudes.
/// </param>
/// <param name="Excluidos">
/// Quiénes, además de quien pide, no pueden aprobar la solicitud según el módulo. Se guardan al pedir y CORE los hace cumplir al resolver; no viajan en el 428, en la
/// consulta ni en el evento. Hasta 100 personas distintas; una persona repetida queda con la exclusión más estricta.
/// </param>
public sealed record PeticionDeAutorizacion(
    string Accion,
    string DocumentoTipo,
    Guid DocumentoId,
    decimal ValorSolicitado,
    UnidadDeValor Unidad,
    decimal LimiteUsuario,
    bool MotivoRequerido,
    Guid? AutorizacionId = null,
    string? Motivo = null,
    string? Descripcion = null,
    IReadOnlyList<DetalleDeAutorizacion>? Detalles = null,
    bool ReservadoParaQuienAutoriza = false,
    IReadOnlyList<ExclusionDeAutorizador>? Excluidos = null);

/// <summary>Un par etiqueta y valor que acompaña a la solicitud (DEC-137). Texto para una persona, nunca identificadores, costo ni margen.</summary>
public sealed record DetalleDeAutorizacion(string Etiqueta, string Valor);

/// <summary>
/// Cuerpo del 428 <c>requiere-autorizacion</c> (catalogo-api §1; SPEC-CORE-002 §5.1). <paramref name="Descripcion"/> y <paramref name="Detalles"/> son los
/// mismos que muestran la lista y el detalle (DEC-137): nunca llevan costo ni margen.
/// </summary>
public sealed record SolicitudDeAutorizacion(
    Guid SolicitudId,
    string Accion,
    bool MotivoRequerido,
    decimal ValorSolicitado,
    UnidadDeValor Unidad,
    decimal LimiteUsuario,
    string Descripcion,
    IReadOnlyList<DetalleDeAutorizacion> Detalles,
    bool Reservada = false);

/// <summary>
/// La operación se sale de la política y necesita una autorización. El anfitrión la responde como 428 con el cuerpo de la solicitud. La
/// solicitud ya está guardada en su propia transacción: la operación que lanza esto se revierte, la solicitud no.
/// </summary>
public sealed class RequiereAutorizacionException(SolicitudDeAutorizacion solicitud)
    : Exception("La operación requiere una autorización de excepción (BR-CORE-004).")
{
    public SolicitudDeAutorizacion Solicitud { get; } = solicitud;
}

/// <summary>
/// Contrato de autorizaciones para los módulos (SPEC-CORE-002 §6.1). Se llama dentro de la operación del módulo, cuando esta ya
/// sabe que el valor pedido excede lo que el usuario puede hacer por sí mismo.
/// </summary>
public interface IAutorizaciones
{
    /// <summary>
    /// Sin <see cref="PeticionDeAutorizacion.AutorizacionId"/>, deja la solicitud pendiente y lanza <see cref="RequiereAutorizacionException"/>.
    /// Con ella, la consume (una sola vez) si está aprobada, vigente y es de esta acción y este documento: devuelve su identificador,
    /// que la bitácora de la operación adjunta. Si no sirve, devuelve el error 422 <c>core.autorizacion.no_valida</c>; si venció y se
    /// puede volver a pedir, lanza <see cref="RequiereAutorizacionException"/> con una solicitud nueva.
    /// </summary>
    Task<Resultado<Guid>> ExigirAsync(PeticionDeAutorizacion peticion, CancellationToken cancelacion);

    /// <summary>
    /// Quién resolvió una autorización de esta empresa y sucursal y cuándo (nula si no existe, es de otra empresa o sucursal, o aún no la resolvió nadie: pendiente o vencida
    /// sin resolver). Se lee con la misma conexión de la operación: sirve dentro de la transacción en que se consumió la autorización.
    /// </summary>
    Task<ResolucionDeAutorizacion?> ResolucionAsync(Guid autorizacionId, CancellationToken cancelacion);

    /// <summary>Lo mismo que <see cref="ResolucionAsync"/> para varias autorizaciones, en una consulta. Las que no tienen resolución no aparecen.</summary>
    Task<IReadOnlyDictionary<Guid, ResolucionDeAutorizacion>> ResolucionesAsync(IReadOnlyCollection<Guid> autorizacionIds, CancellationToken cancelacion);
}

/// <summary>Quién resolvió una autorización (aprobó o rechazó) y cuándo.</summary>
public sealed record ResolucionDeAutorizacion(Guid AutorizadorId, string AutorizadorNombre, DateTimeOffset ResueltaEn);
