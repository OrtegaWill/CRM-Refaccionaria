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
/// Solicitudes entre sucursales (SPEC-INV-003 §5.1, IT-455): crear y cancelar piden <c>inv.traspaso.solicitar</c> (el destino), rechazar <c>inv.traspaso.autorizar</c> (el origen); leer, cualquiera de los tres
/// permisos de traspaso. Rutas nuevas, sin <c>LecturaHistorica</c>. Sin <c>DELETE</c>: 405.
/// </summary>
internal static class RutasDeSolicitudesRed
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);

        grupo.MapGet("/solicitudes-red", ListarAsync).ConSesion();
        grupo.MapPost("/solicitudes-red", SolicitarAsync).ConPermiso(PermisosDeInventarios.TraspasoSolicitar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/solicitudes-red/{id:guid}/cancelar", (Guid id, HttpContext http, IContextoOperacion c, AdministrarSolicitudesRed caso, CancellationToken ct) => ResolverAsync(id, true, http, c, caso, ct))
            .ConPermiso(PermisosDeInventarios.TraspasoSolicitar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/solicitudes-red/{id:guid}/rechazar", (Guid id, HttpContext http, IContextoOperacion c, AdministrarSolicitudesRed caso, CancellationToken ct) => ResolverAsync(id, false, http, c, caso, ct))
            .ConPermiso(PermisosDeInventarios.TraspasoAutorizar).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, AdministrarSolicitudesRed caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(
            http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeSolicitudesRed(ParametrosDeConsulta.Texto(http, "direccion"), ParametrosDeConsulta.Texto(http, "estado"), desde, hasta), pagina, ct));
    }

    private static async Task<IResult> SolicitarAsync(HttpContext http, IContextoOperacion c, AdministrarSolicitudesRed caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeSolicitudRed>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.SolicitarAsync(c.SesionRequerida, peticion, ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/inv/solicitudes-red/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
    }

    private static async Task<IResult> ResolverAsync(Guid id, bool cancelar, HttpContext http, IContextoOperacion c, AdministrarSolicitudesRed caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeResolucionDeSolicitudRed>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, cancelar ? await caso.CancelarAsync(c.SesionRequerida, id, peticion, ct) : await caso.RechazarAsync(c.SesionRequerida, id, peticion, ct));
    }
}
