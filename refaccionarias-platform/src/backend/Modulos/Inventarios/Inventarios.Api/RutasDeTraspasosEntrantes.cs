using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Api;

/// <summary>Traspasos por recibir (SPEC-INV-003 §5.1, IT-456): lo que otras sucursales enviaron, de solo lectura, con <c>inv.traspaso.recibir</c>. Rutas nuevas, sin <c>LecturaHistorica</c>. Recibir llega con IN4.</summary>
internal static class RutasDeTraspasosEntrantes
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet("/traspasos-entrantes", ListarAsync).ConPermiso(PermisosDeInventarios.TraspasoRecibir);
        grupo.MapGet("/traspasos-entrantes/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, ConsultarTraspasosEntrantes caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(PermisosDeInventarios.TraspasoRecibir);
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, ConsultarTraspasosEntrantes caso, CancellationToken ct) =>
        RespuestasApi.TryLeerPagina(http, out var pagina)
            ? RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, ParametrosDeConsulta.Texto(http, "estado"), pagina, ct))
            : RespuestasApi.PeticionMalFormada(http);
}
