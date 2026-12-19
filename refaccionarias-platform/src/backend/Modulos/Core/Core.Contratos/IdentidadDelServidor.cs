using Plataforma.Compartido;

namespace Plataforma.Core.Contratos;

/// <summary>La identidad de la base local: su organización, su empresa (ambas nulas mientras la fila de su sucursal no ha llegado del central) y su sucursal (SPEC-SYN-002 §7.1, enmienda E-1, DEC-293).</summary>
public sealed record IdentidadDelServidor(Guid? OrganizacionId, Guid? EmpresaId, Guid SucursalId);

/// <summary>
/// Lee y fija la identidad de la base de este servidor sin que SYN lea tablas <c>core_*</c> (regla dura 3). La base identifica SU sucursal con la clave
/// <c>sucursal_local</c> de la marca de la instalación (core/0029); puede tener sucursales hermanas. Sin clave, solo se acepta si hay exactamente una
/// organización, una empresa y una sucursal.
/// </summary>
public interface IIdentidadDelServidor
{
    /// <summary>
    /// La identidad local, o <c>null</c> si la base no tiene organización (o su sucursal aún no llegó). Sin clave y con más de una organización, empresa
    /// o sucursal, falla con <see cref="CodigosDeIdentidad.NoEsUnica"/>: no se adivina cuál es.
    /// </summary>
    Task<Resultado<IdentidadDelServidor?>> LeerAsync(CancellationToken cancelacion);

    /// <summary>
    /// Fija la sucursal local si aún no hay clave. Idempotente: la misma no cambia nada (<c>false</c>); una clave distinta no se cambia y falla con
    /// <see cref="CodigosDeIdentidad.SucursalLocalDistinta"/>. Corre dentro de la transacción de quien lo llama.
    /// </summary>
    Task<Resultado<bool>> FijarSucursalLocalAsync(Guid sucursalId, CancellationToken cancelacion);
}

/// <summary>Códigos de error de <see cref="IIdentidadDelServidor"/>.</summary>
public static class CodigosDeIdentidad
{
    public const string NoEsUnica = "core.identidad.no_es_unica";
    public const string SucursalLocalDistinta = "core.identidad.sucursal_local_distinta";
}
