namespace Plataforma.Core.Contratos;

/// <summary>Una PC que probó su posesión en el central y cuya sucursal está en emergencia (SPEC-SYN-005 §7 fila 2; ADR-016; IT-609).</summary>
public sealed record PcEnEmergencia(Guid DispositivoId, Guid OrganizacionId, Guid EmpresaId, Guid SucursalId, Guid EmergenciaId);

/// <summary>
/// Resultado de verificar la PC para la sesión de emergencia: <see cref="Pc"/> solo si la firma es válida, la PC está activa en el central y su sucursal tiene
/// la emergencia abierta. <see cref="MotivoInterno"/> va a la bitácora; nunca viaja al cliente.
/// </summary>
public sealed record VerificacionDePcEnEmergencia(PcEnEmergencia? Pc, string MotivoInterno)
{
    public const string SinEmergencia = "sin_emergencia";
}

/// <summary>
/// Puerto con el que CORE abre y valida la sesión de emergencia en el central sin leer tablas de SYN (IT-609 punto 6). CORE lo define y SYN lo implementa,
/// como los demás puertos de dispositivo.
/// </summary>
public interface IIdentidadDeEmergencia
{
    /// <summary>
    /// Verifica la firma del desafío con la clave pública replicada y consume el desafío (un solo uso, aunque falle). Corre dentro de la transacción de quien
    /// abre la sesión.
    /// </summary>
    Task<VerificacionDePcEnEmergencia> VerificarAsync(PruebaDePosesion prueba, CancellationToken cancelacion);

    /// <summary>Verdadero si la PC sigue activa en esa sucursal y esa emergencia sigue abierta (D6: se comprueba en cada uso).</summary>
    Task<bool> SigueVigenteAsync(Guid empresaId, Guid sucursalId, Guid dispositivoId, Guid emergenciaId, CancellationToken cancelacion);
}
