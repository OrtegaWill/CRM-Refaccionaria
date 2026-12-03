namespace Plataforma.Core.Contratos;

/// <summary>
/// Usuarios que pueden hacer algo en una sucursal (SPEC-CRM-001 §6.1 punto 2). Sin sesión: recibe empresa y sucursal como datos, porque también la llama la tarea
/// programada. Solo lectura, sin transacción propia. Los permisos se evalúan con el mismo evaluador que <see cref="IAlcanceDeConsulta"/>.
/// </summary>
public interface IUsuariosConPermiso
{
    /// <summary>Los usuarios activos que tienen <paramref name="permiso"/> en la sucursal, por nombre e identificador, con el total antes de paginar. <paramref name="q"/> busca en el nombre.</summary>
    Task<(IReadOnlyList<UsuarioResumen> Usuarios, int Total)> ListarAsync(Guid empresaId, Guid sucursalId, string permiso, string? q, int saltar, int tomar, CancellationToken cancelacion);

    /// <summary>De los usuarios dados, los que están activos y tienen el permiso en la sucursal.</summary>
    Task<IReadOnlySet<Guid>> FiltrarAsync(Guid empresaId, Guid sucursalId, string permiso, IReadOnlyCollection<Guid> usuarioIds, CancellationToken cancelacion);
}

/// <summary>Si un módulo está habilitado para una empresa, sin sesión (la tarea programada de CRM). Un módulo sin estado explícito está habilitado, como en el canal.</summary>
public interface IModulosDeEmpresa
{
    Task<bool> EstaHabilitadoAsync(Guid empresaId, string codigoModulo, CancellationToken cancelacion);
}
