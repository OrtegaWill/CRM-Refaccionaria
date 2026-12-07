using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Api;

internal sealed record PeticionDeAltaDeEnlace(string? Codigo, ClavePublicaPeticion? ClavePublica, string? Version);

internal sealed record PeticionDeDesafioDeEnlace(string? EnlaceId);

internal sealed record PeticionDeAccesoDeEnlace(string? EnlaceId, string? Desafio, string? Firma);

/// <summary>
/// Rutas del enlace que sirve el central (SPEC-SYN-002 §7.1, ruta base <c>/api/v1/syn/enlace</c>). Solo las mapea <c>Anfitrion.Central</c>:
/// el servidor de la sucursal no las tiene. Ninguna lleva sesión de PC: el alta se prueba con el código, y el acceso con la firma del desafío.
/// </summary>
public static class RutasDelEnlace
{
    /// <summary>Ruta base del grupo en el central.</summary>
    public const string RutaBase = "/api/v1/syn/enlace";

    private const int LimiteDeCuerpo = 4 * 1024;

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(LimiteDeCuerpo);
        grupo.MapPost("/alta", AltaAsync).WithMetadata(limite);
        grupo.MapPost("/desafios", DesafiarAsync).WithMetadata(limite);
        grupo.MapPost("/accesos", AccederAsync).WithMetadata(limite);
    }

    private static async Task<IResult> AltaAsync(HttpContext http, DarDeAltaElEnlace caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeAltaDeEnlace>(http, cancelacion);
        http.Response.Headers.CacheControl = "no-store";
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var clave = peticion.ClavePublica;
        var respuesta = await caso.EjecutarAsync(
            new ComandoDeAltaDeEnlace(peticion.Codigo, clave?.Kty, clave?.Crv, clave?.X, clave?.Y, peticion.Version, OrigenDe(http)), cancelacion);
        return respuesta.Valor is { } alta
            ? RutasComunes.Json(alta, StatusCodes.Status201Created)
            : RutasComunes.Error(http, StatusCodes.Status422UnprocessableEntity, RutasComunes.TipoRegla, ErroresSincronizacion.AltaNoValida());
    }

    private static async Task<IResult> DesafiarAsync(HttpContext http, EmitirDesafioDeEnlace caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeDesafioDeEnlace>(http, cancelacion);
        http.Response.Headers.CacheControl = "no-store";
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var respuesta = Guid.TryParse(peticion.EnlaceId, out var id)
            ? await caso.EjecutarAsync(id, OrigenDe(http), cancelacion)
            : RespuestaDelEnlace.Sin<DesafioDeEnlaceDto>(ErroresSincronizacion.EnlaceNoValido());
        return respuesta.Valor is { } desafio ? RutasComunes.Json(desafio) : Rechazo(http, respuesta.Rechazo!);
    }

    private static async Task<IResult> AccederAsync(HttpContext http, EmitirAccesoDeEnlace caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeAccesoDeEnlace>(http, cancelacion);
        http.Response.Headers.CacheControl = "no-store";
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var respuesta = Guid.TryParse(peticion.EnlaceId, out var id)
            ? await caso.EjecutarAsync(id, peticion.Desafio, peticion.Firma, cancelacion)
            : RespuestaDelEnlace.Sin<AccesoDeEnlaceDto>(ErroresSincronizacion.EnlaceNoValido());
        return respuesta.Valor is { } acceso ? RutasComunes.Json(acceso) : Rechazo(http, respuesta.Rechazo!);
    }

    private static IResult Rechazo(HttpContext http, RechazoDeEnlace rechazo) => rechazo.PorLimite
        ? RutasComunes.Error(http, StatusCodes.Status429TooManyRequests, RutasComunes.TipoLimite, rechazo.Error)
        : RutasComunes.Error(http, StatusCodes.Status403Forbidden, RutasComunes.TipoAcceso, rechazo.Error);

    private static string OrigenDe(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "desconocido";
}
