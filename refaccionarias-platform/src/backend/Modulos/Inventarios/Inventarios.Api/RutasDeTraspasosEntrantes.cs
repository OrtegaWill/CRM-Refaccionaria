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

/// <summary>Traspasos por recibir (SPEC-INV-003 §5.1, IT-456): lo que otras sucursales enviaron, de solo lectura, con <c>inv.traspaso.recibir</c>. Rutas nuevas, sin <c>LecturaHistorica</c>. Recibir (IT-459, IN4): <c>POST /traspasos-entrantes/{id}/recibir</c>, también con <c>inv.traspaso.recibir</c>.</summary>
internal static class RutasDeTraspasosEntrantes
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet("/traspasos-entrantes", ListarAsync).ConPermiso(PermisosDeInventarios.TraspasoRecibir);
        grupo.MapGet("/traspasos-entrantes/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, ConsultarTraspasosEntrantes caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(PermisosDeInventarios.TraspasoRecibir);
        grupo.MapPost("/traspasos-entrantes/{id:guid}/recibir", RecibirAsync).ConPermiso(PermisosDeInventarios.TraspasoRecibir).Idempotente().WithMetadata(new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo));
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, ConsultarTraspasosEntrantes caso, CancellationToken ct) =>
        RespuestasApi.TryLeerPagina(http, out var pagina)
            ? RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, ParametrosDeConsulta.Texto(http, "estado"), pagina, ct))
            : RespuestasApi.PeticionMalFormada(http);

    private static async Task<IResult> RecibirAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarRecepcionesRed caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeRecepcionRed>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.RecibirAsync(c.SesionRequerida, id, peticion, ct));
    }
}
