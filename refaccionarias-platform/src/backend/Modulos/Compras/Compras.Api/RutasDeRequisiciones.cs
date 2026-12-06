using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Compras.Aplicacion;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Contratos;

namespace Plataforma.Compras.Api;

/// <summary>
/// Requisiciones (SPEC-COM-002 §5.1). Cancelar es de quien la pidió (<c>com.requisicion.registrar</c>) y rechazar del comprador (<c>com.compra.registrar</c>). Leer vale con cualquiera de los dos permisos: lo decide
/// el caso de uso. Un identificador ya registrado con otro contenido responde 409 con el <c>id</c> al nivel del error.
/// </summary>
internal static class RutasDeRequisiciones
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        var limiteDeLineas = new RequestSizeLimitAttribute(1024 * 1024);

        grupo.MapGet("/requisiciones", ListarAsync).ConSesion();
        grupo.MapGet("/requisiciones/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarRequisiciones caso, CancellationToken ct) =>
            Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConSesion();
        grupo.MapPost("/requisiciones", CrearAsync).ConPermiso(PermisosDeCompras.RequisicionRegistrar).Idempotente().WithMetadata(limiteDeLineas);
        grupo.MapPut("/requisiciones/{id:guid}", CambiarAsync).ConPermiso(PermisosDeCompras.RequisicionRegistrar).Idempotente().WithMetadata(limiteDeLineas);
        grupo.MapPost("/requisiciones/{id:guid}/cancelar", CancelarAsync).ConPermiso(PermisosDeCompras.RequisicionRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/requisiciones/{id:guid}/rechazar", RechazarAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limite);
    }

    private static IResult Respuesta<T>(HttpContext http, Resultado<T> r)
        where T : notnull =>
        r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, AdministrarRequisiciones caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !ParametrosDeConsulta.TryBooleano(http, "pendientes", out var pendientes)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return Respuesta(http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeRequisiciones(ParametrosDeConsulta.Texto(http, "estado"), concepto, desde, hasta, pendientes == true), pagina, ct));
    }

    private static async Task<IResult> CrearAsync(HttpContext http, IContextoOperacion c, AdministrarRequisiciones caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeRequisicion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.CrearAsync(c.SesionRequerida, peticion, ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/com/requisiciones/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
    }

    private static async Task<IResult> CambiarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarRequisiciones caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<CambioDeRequisicion>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.CambiarAsync(c.SesionRequerida, id, peticion, campos, ct));
    }

    private static async Task<IResult> CancelarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarRequisiciones caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<AccionDeRequisicion>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.CancelarAsync(c.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> RechazarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarRequisiciones caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<AccionDeRequisicion>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.RechazarAsync(c.SesionRequerida, id, peticion, ct));
    }
}
