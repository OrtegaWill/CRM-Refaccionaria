using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Api;

/// <summary>
/// Conteos, ajustes y mermas (SPEC-INV-002 §5.1). Leer un conteo o un ajuste pide uno de dos permisos («cualquiera de los dos», «los propios»): la ruta pide sesión y el caso de uso decide
/// qué ve cada quien. No hay <c>DELETE</c> de conteo ni de ajuste: responden 405.
/// </summary>
internal static class RutasDeConteosYAjustes
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);

        grupo.MapGet("/conteos", ListarConteosAsync).ConSesion().LecturaHistorica();
        grupo.MapGet("/conteos/{id:guid}", ObtenerConteoAsync).ConSesion().LecturaHistorica();
        grupo.MapPost("/conteos", AbrirAsync).ConPermiso(PermisosDeInventarios.ConteoEjecutar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/conteos/{id:guid}/capturar", CapturarAsync).ConPermiso(PermisosDeInventarios.ConteoEjecutar).Idempotente().WithMetadata(new RequestSizeLimitAttribute(1024 * 1024));
        grupo.MapPost("/conteos/{id:guid}/cerrar", CerrarAsync).ConPermiso(PermisosDeInventarios.ConteoEjecutar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/conteos/{id:guid}/cancelar", CancelarAsync).ConPermiso(PermisosDeInventarios.ConteoEjecutar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/conteos/{id:guid}/autorizar", AutorizarConteoAsync).ConPermiso(PermisosDeInventarios.AjusteAutorizar).Idempotente().WithMetadata(limite);

        grupo.MapGet("/ajustes", ListarAjustesAsync).ConSesion().LecturaHistorica();
        grupo.MapGet("/ajustes/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarAjustes caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConSesion().LecturaHistorica();
        grupo.MapPost("/ajustes", SolicitarAjusteAsync).ConPermiso(PermisosDeInventarios.AjusteSolicitar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/ajustes/{id:guid}/autorizar", AutorizarAjusteAsync).ConPermiso(PermisosDeInventarios.AjusteAutorizar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/ajustes/{id:guid}/rechazar", RechazarAjusteAsync).ConPermiso(PermisosDeInventarios.AjusteAutorizar).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> ListarConteosAsync(HttpContext http, IContextoOperacion c, AdministrarConteos caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "almacenId", out var almacen)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeConteos(almacen, ParametrosDeConsulta.Texto(http, "estado"), desde, hasta), pagina, ct));
    }

    private static async Task<IResult> ObtenerConteoAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarConteos caso, CancellationToken ct) =>
        !RespuestasApi.TryLeerPagina(http, out var pagina)
            ? RespuestasApi.PeticionMalFormada(http)
            : RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ParametrosDeConsulta.Texto(http, "q"), pagina, ct));

    private static async Task<IResult> AbrirAsync(HttpContext http, IContextoOperacion c, AdministrarConteos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeConteo>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.AbrirAsync(c.SesionRequerida, peticion, ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/inv/conteos/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
    }

    private static async Task<IResult> CapturarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarConteos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeCaptura>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.CapturarAsync(c.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> CerrarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarConteos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeCierre>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.CerrarAsync(c.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> CancelarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarConteos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeCancelacion>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.CancelarAsync(c.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> AutorizarConteoAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarConteos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeAutorizacionDeConteo>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.AutorizarAsync(c.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> ListarAjustesAsync(HttpContext http, IContextoOperacion c, AdministrarAjustes caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "almacenId", out var almacen) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(
            http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeAjustes(ParametrosDeConsulta.Texto(http, "estado"), ParametrosDeConsulta.Texto(http, "clase"), almacen, concepto, desde, hasta), pagina, ct));
    }

    private static async Task<IResult> SolicitarAjusteAsync(HttpContext http, IContextoOperacion c, AdministrarAjustes caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeAjuste>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.SolicitarAsync(c.SesionRequerida, peticion, ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/inv/ajustes/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
    }

    private static async Task<IResult> AutorizarAjusteAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarAjustes caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeResolucionDeAjuste>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.AutorizarAsync(c.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> RechazarAjusteAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarAjustes caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeResolucionDeAjuste>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.RechazarAsync(c.SesionRequerida, id, peticion, ct));
    }
}
