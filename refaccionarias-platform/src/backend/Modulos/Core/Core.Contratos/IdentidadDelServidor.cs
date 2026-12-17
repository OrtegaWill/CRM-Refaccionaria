using Plataforma.Compartido;

namespace Plataforma.Core.Contratos;

/// <summary>La identidad de la base local: su organización, su empresa y su sucursal (SPEC-SYN-002 §7.1, enmienda E-1, DEC-293).</summary>
public sealed record IdentidadDelServidor(Guid OrganizacionId, Guid EmpresaId, Guid SucursalId);

/// <summary>
/// Lee la identidad de la base de este servidor sin que SYN lea tablas <c>core_*</c> (regla dura 3). Una base de sucursal tiene una sola organización,
/// una sola empresa y una sola sucursal.
/// </summary>
public interface IIdentidadDelServidor
{
    /// <summary>
    /// La identidad local, o <c>null</c> si la base no tiene organización. Si hay más de una organización, empresa o sucursal, falla con
    /// <see cref="CodigosDeIdentidad.NoEsUnica"/>: no se adivina cuál es.
    /// </summary>
    Task<Resultado<IdentidadDelServidor?>> LeerAsync(CancellationToken cancelacion);
}

/// <summary>Códigos de error de <see cref="IIdentidadDelServidor"/>.</summary>
public static class CodigosDeIdentidad
{
    public const string NoEsUnica = "core.identidad.no_es_unica";
}
