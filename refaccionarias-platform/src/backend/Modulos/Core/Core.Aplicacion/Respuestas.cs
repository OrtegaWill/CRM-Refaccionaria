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

public sealed record SucursalDto(Guid Id, Guid EmpresaId, string Codigo, string Nombre, EstadoSucursal Estado, int Version)
{
    public static SucursalDto De(Sucursal s) => new(s.Id, s.EmpresaId, s.Codigo, s.Nombre, s.Estado, s.Version);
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

public sealed record RolDto(Guid Id, Guid EmpresaId, string Nombre, bool EsSemilla, int Version)
{
    public static RolDto De(Rol r) => new(r.Id, r.EmpresaId, r.Nombre, r.EsSemilla, r.Version);
}

public sealed record AsignacionRolDto(Guid Id, Guid UsuarioId, Guid RolId, TipoDeAlcance TipoAlcance, Guid AlcanceId)
{
    public static AsignacionRolDto De(AsignacionRol a) => new(a.Id, a.UsuarioId, a.RolId, a.TipoAlcance, a.AlcanceId);
}

/// <summary>Una línea del historial de accesos (FR-CORE-006). Lleva el motivo real; es para quien administra, no para el cliente.</summary>
public sealed record AccesoDto(
    Guid Id, Guid? UsuarioId, Guid? SucursalId, EstadoDeSesion Estado, string? Motivo, DateTimeOffset Fecha, DateTimeOffset? CerradaEn)
{
    public static AccesoDto De(Sesion s) => new(s.Id, s.UsuarioId, s.SucursalId, s.Estado, s.Motivo, s.CreadoEn, s.CerradaEn);
}
