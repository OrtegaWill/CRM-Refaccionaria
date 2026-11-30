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
