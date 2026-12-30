using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Api;

internal sealed record PeticionDeEmpresa(
    string? RazonSocial, string? IdentificadorFiscal, string? Moneda, string? ZonaHoraria, bool? PreciosConImpuesto, int? Version);

internal sealed record PeticionDeSucursal(string? Codigo, string? Nombre, int? Version, string? ZonaHoraria = null);

/// <summary>
/// Rutas de organización, empresas y sucursales (catalogo-api: /core/organizacion, /core/empresas, /core/sucursales), con el permiso
/// <c>core.sucursal.administrar</c>. El contexto sale de la sesión (BR-CORE-002): la organización y la empresa nunca vienen en el
/// cuerpo ni en la ruta. Una empresa que no es la de la sesión, o una sucursal de otra empresa, responde 404 (SPEC-CORE-001 §7).
/// </summary>
internal static class RutasDeEmpresasYSucursales
{
    private const string Permiso = PermisosDeCore.SucursalAdministrar;

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RutasComunes.LimiteDeCuerpo);

        grupo.MapGet("/organizacion", ObtenerOrganizacionAsync).ConPermiso(Permiso);

        grupo.MapGet("/empresas", ListarEmpresasAsync).ConPermiso(Permiso);
        grupo.MapGet("/empresas/{id:guid}", ObtenerEmpresaAsync).ConPermiso(Permiso);
        grupo.MapPost("/empresas", CrearEmpresaAsync).ConPermiso(Permiso).EscrituraDelCentral().WithMetadata(limite);
        grupo.MapPut("/empresas/{id:guid}", EditarEmpresaAsync).ConPermiso(Permiso).EscrituraDelCentral().WithMetadata(limite);

        grupo.MapGet("/sucursales", ListarSucursalesAsync).ConPermiso(Permiso);
        grupo.MapGet("/sucursales/{id:guid}", ObtenerSucursalAsync).ConPermiso(Permiso);
        grupo.MapPost("/sucursales", CrearSucursalAsync).ConPermiso(Permiso).EscrituraDelCentral().WithMetadata(limite);
        grupo.MapPut("/sucursales/{id:guid}", EditarSucursalAsync).ConPermiso(Permiso).EscrituraDelCentral().WithMetadata(limite);
        grupo.MapPost("/sucursales/{id:guid}/suspender", SuspenderAsync).ConPermiso(Permiso).EscrituraDelCentral().WithMetadata(limite);
        grupo.MapPost("/sucursales/{id:guid}/reactivar", ReactivarAsync).ConPermiso(Permiso).EscrituraDelCentral().WithMetadata(limite);
        grupo.MapPost("/sucursales/{id:guid}/baja", DarDeBajaAsync).ConPermiso(Permiso).EscrituraDelCentral().WithMetadata(limite);
    }

    private static async Task<IResult> ObtenerOrganizacionAsync(
        HttpContext http, IContextoOperacion contexto, ConsultasDeOrganizacion consultas, CancellationToken cancelacion) =>
        RutasComunes.Respuesta(http, await consultas.ObtenerOrganizacionAsync(contexto.SesionRequerida.OrganizacionId, cancelacion));

    // ---- empresas: solo la de la sesión es visible (FR-CORE-018) ----

    private static async Task<IResult> ListarEmpresasAsync(
        HttpContext http, IContextoOperacion contexto, ConsultasDeOrganizacion consultas, CancellationToken cancelacion)
    {
        if (!RutasComunes.TryLeerPagina(http, out var pagina))
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var sesion = contexto.SesionRequerida;
        var empresa = await consultas.ObtenerEmpresaAsync(sesion.OrganizacionId, sesion.EmpresaId, cancelacion);
        IReadOnlyList<EmpresaDto> datos = empresa.EsCorrecto && pagina.Saltar == 0 ? [empresa.Valor] : [];
        return RutasComunes.Json(new PaginaDeDatos<EmpresaDto>(datos, pagina.Pagina, pagina.Tamano, empresa.EsCorrecto ? 1 : 0));
    }

    private static async Task<IResult> ObtenerEmpresaAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, ConsultasDeOrganizacion consultas, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        return id != sesion.EmpresaId
            ? RutasComunes.ErrorDeRegla(http, ErroresCore.NoExiste("Empresa"))
            : RutasComunes.Respuesta(http, await consultas.ObtenerEmpresaAsync(sesion.OrganizacionId, id, cancelacion));
    }

    private static async Task<IResult> CrearEmpresaAsync(
        HttpContext http, IContextoOperacion contexto, CrearEmpresa caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeEmpresa>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var sesion = contexto.SesionRequerida;
        var resultado = await caso.EjecutarAsync(sesion.OrganizacionId, Datos(peticion), RutasComunes.Origen(sesion), cancelacion);
        return resultado.EsCorrecto
            ? RutasComunes.Creado($"/api/v1/core/empresas/{resultado.Valor.Id}", resultado.Valor)
            : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarEmpresaAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, EditarEmpresa caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeEmpresa>(http, cancelacion);
        if (peticion?.Version is not { } version)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var sesion = contexto.SesionRequerida;
        return id != sesion.EmpresaId
            ? RutasComunes.ErrorDeRegla(http, ErroresCore.NoExiste("Empresa"))
            : RutasComunes.Respuesta(http, await caso.EjecutarAsync(sesion.OrganizacionId, id, version, Datos(peticion), RutasComunes.Origen(sesion), cancelacion));
    }

    private static DatosDeEmpresa Datos(PeticionDeEmpresa p) =>
        new(p.RazonSocial, p.IdentificadorFiscal, p.Moneda, p.ZonaHoraria, p.PreciosConImpuesto ?? false);

    // ---- sucursales: siempre las de la empresa de la sesión ----

    private static async Task<IResult> ListarSucursalesAsync(
        HttpContext http, IContextoOperacion contexto, ConsultasDeOrganizacion consultas, CancellationToken cancelacion) =>
        RutasComunes.TryLeerPagina(http, out var pagina)
            ? RutasComunes.Json(await consultas.ListarSucursalesPaginaAsync(contexto.SesionRequerida.EmpresaId, pagina, cancelacion))
            : RutasComunes.PeticionMalFormada(http);

    private static async Task<IResult> ObtenerSucursalAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, ConsultasDeOrganizacion consultas, CancellationToken cancelacion) =>
        RutasComunes.Respuesta(http, await consultas.ObtenerSucursalAsync(contexto.SesionRequerida.EmpresaId, id, cancelacion));

    private static async Task<IResult> CrearSucursalAsync(
        HttpContext http, IContextoOperacion contexto, CrearSucursal caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeSucursal>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var sesion = contexto.SesionRequerida;
        var resultado = await caso.EjecutarAsync(sesion.OrganizacionId, sesion.EmpresaId, peticion.Codigo, peticion.Nombre, RutasComunes.Origen(sesion), cancelacion, peticion.ZonaHoraria);
        return resultado.EsCorrecto
            ? RutasComunes.Creado($"/api/v1/core/sucursales/{resultado.Valor.Id}", resultado.Valor)
            : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarSucursalAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, EditarSucursal caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeSucursal>(http, cancelacion);
        if (peticion?.Version is not { } version)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var sesion = contexto.SesionRequerida;
        return RutasComunes.Respuesta(http, await caso.EjecutarAsync(sesion.EmpresaId, id, version, peticion.Nombre, RutasComunes.Origen(sesion), cancelacion, peticion.ZonaHoraria));
    }

    private static async Task<IResult> SuspenderAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, SuspenderSucursal caso, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        return RutasComunes.Respuesta(http, await caso.EjecutarAsync(sesion.EmpresaId, id, sesion.SucursalId, RutasComunes.Origen(sesion), cancelacion));
    }

    private static async Task<IResult> ReactivarAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, ReactivarSucursal caso, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        return RutasComunes.Respuesta(http, await caso.EjecutarAsync(sesion.EmpresaId, id, RutasComunes.Origen(sesion), cancelacion));
    }

    private static async Task<IResult> DarDeBajaAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, DarDeBajaSucursal caso, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        return RutasComunes.Respuesta(http, await caso.EjecutarAsync(sesion.EmpresaId, id, sesion.SucursalId, RutasComunes.Origen(sesion), cancelacion));
    }
}
