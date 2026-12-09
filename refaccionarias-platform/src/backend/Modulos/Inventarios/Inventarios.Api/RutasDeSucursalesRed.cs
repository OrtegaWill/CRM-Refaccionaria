using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Inventarios.Aplicacion;

namespace Plataforma.Inventarios.Api;

/// <summary>
/// <c>GET /inv/sucursales-red</c> (IT-463): sucursales activas de la red para elegir destino de un traspaso. Ruta nueva sin <c>LecturaHistorica</c>; el permiso
/// (<c>inv.traspaso.solicitar</c> o <c>inv.traspaso.autorizar</c>) lo resuelve el caso de uso, porque <c>ConPermiso</c> admite uno solo.
/// </summary>
internal static class RutasDeSucursalesRed
{
    public static void Mapear(IEndpointRouteBuilder grupo) =>
        grupo.MapGet("/sucursales-red", ListarAsync).ConSesion();

    private static async Task<IResult> ListarAsync(HttpContext http, ConsultarSucursalesRed caso, CancellationToken ct) =>
        RespuestasApi.Respuesta(http, await caso.ListarAsync(ct));
}
