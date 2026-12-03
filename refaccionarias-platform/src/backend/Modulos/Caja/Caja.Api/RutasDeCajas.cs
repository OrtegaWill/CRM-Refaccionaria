using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Caja.Aplicacion;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Api;

/// <summary>Cajas (SPEC-POS-001 §5.1). Escribir pide <c>core.sucursal.administrar</c>; leer, ese permiso o <c>pos.turno.abrir</c>. Los dos permisos son de CORE, no de POS: la regla de arquitectura exige que cada ruta use permisos de su módulo, así que la ruta pide sesión y el caso de uso comprueba el permiso (403). No hay <c>DELETE</c>: se desactiva.</summary>
internal static class RutasDeCajas
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        grupo.MapGet("/cajas", ListarAsync).ConSesion();
        grupo.MapGet("/cajas/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarCajas caso, CancellationToken ct) =>
            RespuestasCaja.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConSesion();
        grupo.MapPost("/cajas", CrearAsync).ConSesion().Idempotente().WithMetadata(limite);
        grupo.MapPut("/cajas/{id:guid}", ActualizarAsync).ConSesion().Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, AdministrarCajas caso, CancellationToken ct) =>
        !RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryBooleano(http, "activa", out var activa)
            ? RespuestasApi.PeticionMalFormada(http)
            : RespuestasCaja.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, activa, pagina, ct));

    private static async Task<IResult> CrearAsync(HttpContext http, IContextoOperacion c, AdministrarCajas caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeCaja>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.CrearAsync(c.SesionRequerida, peticion, ct);
        return RespuestasCaja.Creado(http, r, r.EsCorrecto ? $"/api/v1/pos/cajas/{r.Valor.Id}" : string.Empty);
    }

    private static async Task<IResult> ActualizarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarCajas caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeCambioDeCaja>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasCaja.Respuesta(http, await caso.ActualizarAsync(c.SesionRequerida, id, peticion, campos, ct));
    }
}
