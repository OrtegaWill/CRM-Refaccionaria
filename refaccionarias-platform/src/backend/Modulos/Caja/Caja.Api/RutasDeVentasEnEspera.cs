using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Caja.Aplicacion;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Caja.Api;

/// <summary>Ventas en espera (SPEC-POS-001 §5.1, <c>ven.venta.crear</c>, de VEN, del que POS depende: las escrituras lo declaran en la ruta, IT-677, y el caso de uso lo vuelve a comprobar): el carrito sin precios. <c>DELETE</c> la recupera: la devuelve y la elimina en la misma operación.</summary>
internal static class RutasDeVentasEnEspera
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(256 * 1024);
        var limiteSinCuerpo = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        grupo.MapPost("/ventas-espera", CrearAsync).ConPermiso(PermisosDeVentas.VentaCrear).Idempotente().WithMetadata(limite);
        grupo.MapGet("/ventas-espera", ListarAsync).ConSesion();
        grupo.MapGet("/ventas-espera/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarVentasEnEspera caso, CancellationToken ct) =>
            RespuestasCaja.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConSesion();
        grupo.MapDelete("/ventas-espera/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarVentasEnEspera caso, CancellationToken ct) =>
            RespuestasCaja.Respuesta(http, await caso.RecuperarAsync(c.SesionRequerida, id, ct))).ConPermiso(PermisosDeVentas.VentaCrear).Idempotente().WithMetadata(limiteSinCuerpo);
    }

    private static async Task<IResult> CrearAsync(HttpContext http, IContextoOperacion c, AdministrarVentasEnEspera caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeVentaEnEspera>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.CrearAsync(c.SesionRequerida, peticion, ct);
        return RespuestasCaja.Creado(http, r, r.EsCorrecto ? $"/api/v1/pos/ventas-espera/{r.Valor.Id}" : string.Empty);
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, AdministrarVentasEnEspera caso, CancellationToken ct) =>
        !RespuestasApi.TryLeerPagina(http, out var pagina) ? RespuestasApi.PeticionMalFormada(http) : RespuestasCaja.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, pagina, ct));
}
