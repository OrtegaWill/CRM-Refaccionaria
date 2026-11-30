namespace Plataforma.Core.Contratos;

/// <summary>
/// Quién opera y desde dónde, tomado de la sesión validada y nunca de lo que envía el cliente (BR-CORE-002). La empresa, la
/// sucursal y el dispositivo son los de la sesión.
/// </summary>
public sealed record SesionActual(
    Guid SesionId,
    Guid UsuarioId,
    Guid OrganizacionId,
    Guid EmpresaId,
    Guid SucursalId,
    Guid DispositivoId,
    bool DebeCambiarContrasena);

/// <summary>
/// Contexto de la operación en curso: el lado que lee la sesión (SPEC-CORE-001 §11). Lo llena el canal de peticiones, que
/// llega en el paso 4; mientras tanto lo llena quien valide la sesión. Dura lo que dura la petición.
/// </summary>
public interface IContextoOperacion
{
    /// <summary>La sesión de la petición, o nulo si no hay una validada.</summary>
    SesionActual? Sesion { get; }

    /// <summary>La sesión de la petición. Pedirla sin que haya una validada es un error de programación.</summary>
    SesionActual SesionRequerida => Sesion ?? throw new InvalidOperationException("La petición no tiene una sesión validada.");
}
