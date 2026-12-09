namespace Plataforma.Core.Contratos;

/// <summary>Ciclo de vida de una sucursal (SPEC-CORE-001, FR-CORE-003).</summary>
public enum EstadoSucursal
{
    /// <summary>Opera con normalidad.</summary>
    Activa,

    /// <summary>No acepta operaciones nuevas y conserva su historia. Se reactiva.</summary>
    Suspendida,

    /// <summary>Definitiva: conserva su historia en solo lectura, no se edita, no se reactiva y no recibe operaciones (DEC-075).</summary>
    Baja,
}

/// <summary>Lo que otros módulos pueden saber de una sucursal.</summary>
public sealed record SucursalConsultada(Guid Id, Guid EmpresaId, string Codigo, string Nombre, EstadoSucursal Estado)
{
    /// <summary>Solo una sucursal activa acepta operaciones nuevas.</summary>
    public bool AceptaOperaciones => Estado == EstadoSucursal.Activa;
}

/// <summary>
/// Consulta de sucursales para otros módulos (SPEC-CORE-001 §6.4). Una sucursal de otra empresa se trata igual que una
/// inexistente (SPEC-CORE-001 §7: acceso a un recurso de otra empresa o sucursal, 404).
/// </summary>
public interface ISucursales
{
    /// <returns>La sucursal, o nulo si no existe o no pertenece a la empresa.</returns>
    Task<SucursalConsultada?> ConsultarAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion);

    /// <summary>
    /// Solo las sucursales ACTIVAS de esa empresa, en orden por nombre y luego por identificador (IT-463, SPEC-INV-003 §5.1). Una suspendida, una dada de baja
    /// o una de otra empresa no aparece. La empresa la toma quien llama de su sesión, nunca del cliente.
    /// </summary>
    Task<IReadOnlyList<SucursalConsultada>> ListarActivasAsync(Guid empresaId, CancellationToken cancelacion);

    /// <summary>
    /// Todas las sucursales de la base, sin acotar por empresa. Solo para los comandos del servidor (por ejemplo, el de la primera
    /// PC), que se ejecutan sin sesión: quien los corre ya tiene acceso al servidor (DEC-101).
    /// </summary>
    Task<IReadOnlyList<SucursalConsultada>> ListarTodasAsync(CancellationToken cancelacion);
}

/// <summary>
/// Puerto para impedir la suspensión de una sucursal (SPEC-CORE-001 §6.4, IT-004 P8). Cualquier módulo lo implementa y
/// devuelve sus motivos en texto; CORE no conoce a esos módulos. Si algún motivo vuelve, la suspensión se rechaza con ellos.
/// Se llama dentro de la transacción de la operación: la implementación lee solo las tablas de su propio módulo.
/// </summary>
public interface IImpedimentoSuspension
{
    /// <returns>Los motivos por los que no se puede suspender; vacío si no hay impedimento.</returns>
    Task<IReadOnlyList<string>> MotivosAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion);
}
