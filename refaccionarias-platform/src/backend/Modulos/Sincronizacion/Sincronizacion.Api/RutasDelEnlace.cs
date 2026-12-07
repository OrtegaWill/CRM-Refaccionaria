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

/// <summary>Error de <c>POST /eventos</c>: el formato de <c>catalogo-api.md</c> más <c>recibidoHasta</c> (hueco) o <c>epocaVigente</c> (época), según el caso.</summary>
internal sealed record ErrorDeLote(string Tipo, string Codigo, string Mensaje, string Correlacion, long? RecibidoHasta, int? EpocaVigente, string? VersionMinima = null);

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

        // SYN-02 (IT-411): el token del enlace va en la cabecera Authorization (Bearer); la identidad sale del enlace, nunca del cuerpo.
        grupo.MapPost("/eventos", EventosAsync);
        grupo.MapPost("/latido", LatidoAsync).WithMetadata(limite);
    }

    private static async Task<IResult> EventosAsync(
        HttpContext http, VerificarTokenDeEnlace verificar, TopeDeLlamadasDelEnlace topeDeLlamadas, RecibirEventos caso,
        Microsoft.Extensions.Options.IOptions<OpcionesDelEnlace> opciones, CancellationToken cancelacion)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IdentificarAsync(http, verificar, cancelacion) is not { } identidad)
        {
            return http.Items[ClaveDelRechazo] as IResult ?? Results.StatusCode(StatusCodes.Status401Unauthorized);
        }

        if (PasoDelTope(http, topeDeLlamadas, identidad) is { } demasiadas)
        {
            return demasiadas;
        }

        // Tope del cuerpo descomprimido (SPEC-SYN-002 §10, §12): por encima, 413 y la sucursal parte el lote.
        var tope = opciones.Value.BytesPorLote;
        using var cuerpo = new MemoryStream();
        var bufer = new byte[16 * 1024];
        int leidos;
        while ((leidos = await http.Request.Body.ReadAsync(bufer, cancelacion)) > 0)
        {
            if (cuerpo.Length + leidos > tope)
            {
                return RutasComunes.Error(http, StatusCodes.Status413PayloadTooLarge, RutasComunes.TipoPeticion, ErroresSincronizacion.PeticionMalFormada(), "lote_excede_el_tope");
            }

            cuerpo.Write(bufer, 0, leidos);
        }

        LoteDeEventos? lote;
        try
        {
            lote = System.Text.Json.JsonSerializer.Deserialize<LoteDeEventos>(cuerpo.ToArray(), RutasComunes.OpcionesJson);
        }
        catch (System.Text.Json.JsonException)
        {
            lote = null;
        }

        if (lote?.Eventos is null || lote.Eventos.Any(e => e is null || string.IsNullOrEmpty(e.Tipo) || e.Datos.ValueKind != System.Text.Json.JsonValueKind.Object))
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var respuesta = await caso.EjecutarAsync(identidad, lote, cancelacion);
        if (respuesta.Confirmacion is { } confirmacion)
        {
            return RutasComunes.Json(confirmacion);
        }

        var rechazo = respuesta.Rechazo!;
        var tipo = rechazo.Estado switch
        {
            StatusCodes.Status403Forbidden => RutasComunes.TipoAcceso,
            StatusCodes.Status409Conflict => RutasComunes.TipoConflicto,
            _ => RutasComunes.TipoRegla,
        };
        return Results.Json(
            new ErrorDeLote(
                tipo, rechazo.Error.Codigo, rechazo.Error.Mensaje, http.Response.Headers["X-Correlacion"].ToString(), rechazo.RecibidoHasta, rechazo.EpocaVigente, rechazo.VersionMinima),
            RutasComunes.OpcionesJson, statusCode: rechazo.Estado);
    }

    private static async Task<IResult> LatidoAsync(
        HttpContext http, VerificarTokenDeEnlace verificar, TopeDeLlamadasDelEnlace topeDeLlamadas, RecibirLatido caso,
        Microsoft.Extensions.Options.IOptions<OpcionesDelEnlace> opciones, CancellationToken cancelacion)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (await IdentificarAsync(http, verificar, cancelacion) is not { } identidad)
        {
            return http.Items[ClaveDelRechazo] as IResult ?? Results.StatusCode(StatusCodes.Status401Unauthorized);
        }

        if (PasoDelTope(http, topeDeLlamadas, identidad) is { } demasiadas)
        {
            return demasiadas;
        }

        var latido = await RutasComunes.LeerAsync<LatidoDeSucursal>(http, cancelacion);
        if (latido is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        // D-411-2: el latido trae la versión de la aplicación; si es menor que la mínima, 422 con versionMinima y no se guarda nada.
        var minima = opciones.Value.VersionMinima;
        if (VersionDeLaSucursal.NoSoportada(latido.Version, minima))
        {
            var error = ErroresSincronizacion.VersionNoSoportada();
            return Results.Json(
                new ErrorDeLote(RutasComunes.TipoRegla, error.Codigo, error.Mensaje, http.Response.Headers["X-Correlacion"].ToString(), null, null, minima),
                RutasComunes.OpcionesJson, statusCode: StatusCodes.Status422UnprocessableEntity);
        }

        return RutasComunes.Json(await caso.EjecutarAsync(identidad, latido, cancelacion));
    }

    /// <summary>Tope de llamadas por enlace (§10, D-411-3): por encima, 429 con <c>Retry-After</c>; la sucursal espera ese tiempo (§7.1).</summary>
    private static IResult? PasoDelTope(HttpContext http, TopeDeLlamadasDelEnlace tope, IdentidadDelEnlace identidad)
    {
        if (tope.Contar(identidad.EnlaceId) is not { } espera)
        {
            return null;
        }

        http.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(espera.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return RutasComunes.Error(http, StatusCodes.Status429TooManyRequests, RutasComunes.TipoLimite, ErroresSincronizacion.DemasiadasLlamadasDelEnlace());
    }

    private const string ClaveDelRechazo = "syn.enlace.rechazo";

    /// <summary>Token vencido o desconocido: 401 (la sucursal pide otro). Enlace suspendido o revocado: 403 con su código (§7.1).</summary>
    private static async Task<IdentidadDelEnlace?> IdentificarAsync(HttpContext http, VerificarTokenDeEnlace verificar, CancellationToken cancelacion)
    {
        var cabecera = http.Request.Headers.Authorization.ToString();
        var token = cabecera.StartsWith("Bearer ", StringComparison.Ordinal) ? cabecera["Bearer ".Length..].Trim() : null;
        var respuesta = await verificar.EjecutarAsync(token, cancelacion);
        if (respuesta.Valor is { } identidad)
        {
            return identidad;
        }

        var error = respuesta.Rechazo!.Error;
        http.Items[ClaveDelRechazo] = error.Codigo == ErroresSincronizacion.CodigoEnlaceNoValido
            ? RutasComunes.Error(http, StatusCodes.Status401Unauthorized, RutasComunes.TipoAcceso, error)
            : RutasComunes.Error(http, StatusCodes.Status403Forbidden, RutasComunes.TipoAcceso, error);
        return null;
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
