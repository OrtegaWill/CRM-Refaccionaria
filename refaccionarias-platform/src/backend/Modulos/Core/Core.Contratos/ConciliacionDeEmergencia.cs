namespace Plataforma.Core.Contratos;

/// <summary>Una emergencia del central en conciliación (SPEC-SYN-005 §4; ADR-015 punto 9), tal como la recibe cada participante.</summary>
public sealed record EmergenciaEnConciliacion(Guid EmergenciaId, Guid OrganizacionId, Guid EmpresaId, Guid SucursalId, int Epoca, DateTimeOffset AbiertaEn);

/// <summary>Una diferencia de la verificación (ADR-015 punto 9.4): qué no cuadra, lo que dice el central y lo que dice la sucursal.</summary>
public sealed record DiferenciaDeConciliacion(string Modulo, string Concepto, string? Central, string? Sucursal);

/// <summary>
/// Un módulo que participa en la conciliación de una emergencia en el central (SPEC-SYN-005 §8 y §11; ADR-015 punto 9; IT-683). SYN lo llama en
/// su propia transacción (la lee por <c>IConexionOperacion</c>), con la fila de la emergencia bloqueada y el candado de aplicación de la sucursal:
/// <list type="number">
/// <item>Paso 1, <see cref="CerrarAsync"/>: deja de aceptar operaciones de emergencia y cierra lo abierto (por ejemplo, los turnos con su corte).</item>
/// <item>Paso 3, <see cref="EntregarAsync"/>: deja listo para la sucursal lo que hizo en la época de emergencia.</item>
/// <item>Paso 4, <see cref="VerificarAsync"/>: compara totales con la sucursal; una lista vacía es «cuadra».</item>
/// </list>
/// Cada paso puede repetirse tras un paro: debe ser idempotente por identificador global (BR-SYN-004). Un <see cref="InvalidOperationException"/>
/// revierte el paso y se reintenta en la vuelta siguiente. Hoy ningún módulo lo implementa.
/// </summary>
public interface IParticipanteDeConciliacionDeEmergencia
{
    /// <summary>Código del módulo (para el detalle del paso y las diferencias).</summary>
    string Modulo { get; }

    Task CerrarAsync(EmergenciaEnConciliacion emergencia, CancellationToken cancelacion);

    Task EntregarAsync(EmergenciaEnConciliacion emergencia, CancellationToken cancelacion);

    Task<IReadOnlyList<DiferenciaDeConciliacion>> VerificarAsync(EmergenciaEnConciliacion emergencia, CancellationToken cancelacion);
}
