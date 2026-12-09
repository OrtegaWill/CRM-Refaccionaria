using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

public sealed record OrganizacionDto(Guid Id, string Nombre, bool Activo, int Version)
{
    public static OrganizacionDto De(Organizacion o) => new(o.Id, o.Nombre, o.Activo, o.Version);
}

public sealed record EmpresaDto(
    Guid Id,
    Guid OrganizacionId,
    string RazonSocial,
    string IdentificadorFiscal,
    string Moneda,
    string ZonaHoraria,
    bool PreciosConImpuesto,
    bool Activo,
    int Version)
{
    public static EmpresaDto De(Empresa e) =>
        new(e.Id, e.OrganizacionId, e.RazonSocial, e.IdentificadorFiscal, e.Moneda, e.ZonaHoraria, e.PreciosConImpuesto, e.Activo, e.Version);
}

public sealed record SucursalDto(
    Guid Id, Guid EmpresaId, string Codigo, string Nombre, EstadoSucursal Estado, int Version, string? ZonaHoraria = null, string? ZonaEfectiva = null)
{
    /// <summary><paramref name="zonaDeLaEmpresa"/> resuelve la zona efectiva de una sucursal que hereda; sin ella, la efectiva es la propia.</summary>
    public static SucursalDto De(Sucursal s, string? zonaDeLaEmpresa = null) =>
        new(s.Id, s.EmpresaId, s.Codigo, s.Nombre, s.Estado, s.Version, s.ZonaHoraria, s.ZonaHoraria ?? zonaDeLaEmpresa);
}

/// <summary>Lo que se sabe de un usuario hacia afuera. Nunca lleva el resumen de la contraseña ni contadores internos.</summary>
public sealed record UsuarioDto(
    Guid Id,
    Guid OrganizacionId,
    string NombreAcceso,
    string Nombre,
    EstadoDeUsuario Estado,
    bool DebeCambiarContrasena,
    int Version)
{
    public static UsuarioDto De(Usuario u) =>
        new(u.Id, u.OrganizacionId, u.NombreAcceso, u.Nombre, u.Estado, u.DebeCambiarContrasena, u.Version);
}

/// <summary>Un rol. <c>EmpresaId</c> es nulo solo en un rol semilla, que es una plantilla de la plataforma.</summary>
public sealed record RolDto(Guid Id, Guid? EmpresaId, string Nombre, bool EsSemilla, int Version)
{
    public static RolDto De(Rol r) => new(r.Id, r.EmpresaId, r.Nombre, r.EsSemilla, r.Version);
}

/// <summary>Un permiso de un rol; <c>Limite</c> nulo significa sin límite.</summary>
public sealed record PermisoDeRolDto(string Permiso, decimal? Limite);

/// <summary>Un rol con su conjunto de permisos.</summary>
public sealed record RolDetalleDto(Guid Id, Guid? EmpresaId, string Nombre, bool EsSemilla, int Version, IReadOnlyList<PermisoDeRolDto> Permisos)
{
    public static RolDetalleDto De(Rol r, IEnumerable<ConcesionDeRol> permisos) =>
        new(r.Id, r.EmpresaId, r.Nombre, r.EsSemilla, r.Version, [.. permisos.Select(p => new PermisoDeRolDto(p.Permiso, p.Limite))]);
}

/// <summary>Una entrada del catálogo de permisos (<c>GET /core/permisos</c>).</summary>
public sealed record PermisoDto(string Codigo, string Modulo, string Descripcion, bool AdmiteLimite)
{
    public static PermisoDto De(Permiso p) => new(p.Codigo, p.Modulo, p.Descripcion, p.AdmiteLimite);
}

public sealed record AsignacionRolDto(Guid Id, Guid UsuarioId, Guid RolId, TipoDeAlcance TipoAlcance, Guid AlcanceId)
{
    public static AsignacionRolDto De(AsignacionRol a) => new(a.Id, a.UsuarioId, a.RolId, a.TipoAlcance, a.AlcanceId);
}

/// <summary>Una línea del historial de accesos (FR-CORE-006). Lleva el motivo real; es para quien administra, no para el cliente.</summary>
public sealed record AccesoDto(
    Guid Id, Guid? UsuarioId, Guid? SucursalId, EstadoDeSesion Estado, string? Motivo, DateTimeOffset Fecha, DateTimeOffset? CerradaEn, Guid? DispositivoId)
{
    public static AccesoDto De(Sesion s) => new(s.Id, s.UsuarioId, s.SucursalId, s.Estado, s.Motivo, s.CreadoEn, s.CerradaEn, s.DispositivoId);
}
