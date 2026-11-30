namespace Plataforma.Core.Contratos;

/// <summary>Estado de una terminal ante el servidor de la sucursal (PS-03).</summary>
public enum EstadoDeDispositivo
{
    /// <summary>Enrolada y autorizada para operar.</summary>
    Activo,

    /// <summary>Pidió enrolarse y aún no está autorizada.</summary>
    Pendiente,

    /// <summary>Bloqueada: una terminal robada se bloquea sin cambiar contraseñas (ADR-010).</summary>
    Bloqueado,
}

/// <summary>Lo que se sabe de una terminal reconocida: quién es, a qué sucursal pertenece y en qué estado está.</summary>
public sealed record DispositivoVerificado(Guid DispositivoId, Guid SucursalId, EstadoDeDispositivo Estado);

/// <summary>
/// Puerto que valida el token de terminal (ADR-010, IT-005 P1). CORE lo define y SYN lo implementará cuando exista el
/// enrolamiento (SPEC-SYN-001): SYN depende de CORE, nunca al revés. Mientras tanto, la única implementación es la de
/// desarrollo, que el arranque rechaza fuera de los entornos de desarrollo y pruebas.
/// </summary>
public interface IVerificadorDispositivo
{
    /// <summary>
    /// Verdadero solo en una implementación provisional para desarrollo. El arranque en producción se detiene si alguna
    /// de las registradas lo declara. Una implementación real no lo sobrescribe.
    /// </summary>
    bool EsDeDesarrollo => false;

    /// <returns>La terminal, o nulo si el token falta o no se reconoce.</returns>
    Task<DispositivoVerificado?> VerificarAsync(string? token, CancellationToken cancelacion);
}
