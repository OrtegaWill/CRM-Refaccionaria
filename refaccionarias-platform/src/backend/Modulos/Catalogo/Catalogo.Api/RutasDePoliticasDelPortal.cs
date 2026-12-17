using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Catalogo.Aplicacion;
using Plataforma.Catalogo.Contratos;
using Plataforma.Catalogo.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Api;

/// <summary>
/// Política de precio de sucursal desde el portal central (SPEC-CAT-002 §5 «Desde el portal central»; SPEC-SYN-003 §6 «Política de precios»; enmienda E8;
/// IT-702). La empresa sale del alcance de la sesión del portal (<see cref="IPermisosDelPortal"/>): <c>empresaId</c> es un filtro que se cruza con él y nunca
/// lo amplía; sin él, la única empresa que alcanza la sesión. Lo ajeno o inexistente responde 404 <c>core.no_existe</c>; lo visible sin el permiso, 403.
/// Consulta con <c>cat.precio.consultar</c> de la empresa o de alguna de sus sucursales (D1); el cambio, con <c>cat.precio.administrar</c> de toda la
/// empresa (N1), sin segundo factor repetido (DEC-284). La ruta traduce la sesión a <see cref="SesionDeOficina"/>. Sin evento: viaja en la versión. El
/// anfitrión central aplica el filtro de sesión completa al grupo.
/// </summary>
public static class RutasDePoliticasDelPortal
{
    private const string Ruta = "/cat/politicas-precio-sucursal";

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        grupo.MapGet(Ruta, ListarAsync);
        grupo.MapPut(Ruta, FijarAsync).WithMetadata(limite);
    }

    private static SesionDePortal Sesion(ISesionDePortalActual actual) =>
        actual.Sesion ?? throw new InvalidOperationException("Ruta del portal sin el filtro de sesión.");

    private static IResult SinPermiso(HttpContext http) =>
        RespuestasApi.ErrorDeRegla(http, new ErrorRegla(RespuestasApi.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal."));

    /// <summary>La empresa pedida o, sin ella, la única que alcanza la sesión. Todavía sin cruzar con el alcance.</summary>
    private static IResult? Empresa(HttpContext http, SesionDePortal sesion, out Guid empresaId)
    {
        empresaId = Guid.Empty;
        if (!ParametrosDeConsulta.TryGuid(http, "empresaId", out var pedida))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        if ((pedida ?? sesion.EmpresaId) is not { } empresa)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresCatalogo.DatosInvalidos([new DetalleError("empresaId", "Obligatorio: la sesión alcanza varias empresas.")]));
        }

        empresaId = empresa;
        return null;
    }

    private static IResult? Rechazo(HttpContext http, AccesoDelPortal acceso) => acceso switch
    {
        AccesoDelPortal.Permitido => null,
        AccesoDelPortal.SinPermiso => SinPermiso(http),
        _ => RespuestasApi.ErrorDeRegla(http, ErroresCatalogo.NoExiste("Empresa")),
    };

    /// <summary>
    /// Consulta (D1): con el permiso en toda la empresa o en alguna sucursal de esa empresa del alcance. Si no, 403 si la empresa es visible y 404 si no.
    /// </summary>
    private static async Task<AccesoDelPortal> AccesoDeConsultaAsync(SesionDePortal sesion, Guid empresaId, IPermisosDelPortal permisos, CancellationToken ct)
    {
        var deEmpresa = await permisos.EnEmpresaAsync(sesion, empresaId, PermisosDeCatalogo.PrecioConsultar, ct);
        if (deEmpresa.Acceso != AccesoDelPortal.SinPermiso)
        {
            return deEmpresa.Acceso;
        }

        foreach (var sucursalId in sesion.SucursalesPermitidas.Distinct())
        {
            var alcance = await permisos.EnSucursalAsync(sesion, sucursalId, PermisosDeCatalogo.PrecioConsultar, ct);
            if (alcance.Acceso == AccesoDelPortal.Permitido && alcance.EmpresaId == empresaId)
            {
                return AccesoDelPortal.Permitido;
            }
        }

        return AccesoDelPortal.SinPermiso;
    }

    private static async Task<IResult> ListarAsync(
        HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, AdministrarPoliticasDePrecioSucursal caso, CancellationToken ct)
    {
        var sesion = Sesion(actual);
        if (Empresa(http, sesion, out var empresaId) is { } invalida)
        {
            return invalida;
        }

        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "listaPrecioId", out var lista))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return Rechazo(http, await AccesoDeConsultaAsync(sesion, empresaId, permisos, ct))
            ?? RespuestasApi.Json(await caso.ListarAsync(new SesionDeOficina(empresaId, sesion.UsuarioId), lista, pagina, ct));
    }

    private static async Task<IResult> FijarAsync(
        HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, AdministrarPoliticasDePrecioSucursal caso, CancellationToken ct)
    {
        var sesion = Sesion(actual);
        if (Empresa(http, sesion, out var empresaId) is { } invalida)
        {
            return invalida;
        }

        var alcance = await permisos.EnEmpresaAsync(sesion, empresaId, PermisosDeCatalogo.PrecioAdministrar, ct);
        if (Rechazo(http, alcance.Acceso) is { } rechazo)
        {
            return rechazo;
        }

        var peticion = await RespuestasApi.LeerAsync<PeticionDePoliticaDePrecioSucursal>(http, ct);
        return peticion is null
            ? RespuestasApi.PeticionMalFormada(http)
            : RespuestasApi.Respuesta(http, await caso.FijarAsync(new SesionDeOficina(alcance.EmpresaId, sesion.UsuarioId), peticion, ct));
    }
}
