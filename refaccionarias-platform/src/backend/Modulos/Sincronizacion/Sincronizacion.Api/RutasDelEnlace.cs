using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Api;

internal sealed record PeticionDeAltaDeEnlace(string? Codigo, ClavePublicaPeticion? ClavePublica, string? Version, IdentidadDelAlta? Identidad = null);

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

    /// <summary>
    /// Tope del cuerpo de un lote de eventos (SPEC-SYN-002 §12: 1 MB), comprimido y descomprimido. Es fijo y manda: <c>BytesPorLote</c> puede ser menor,
    /// y con uno mayor el servidor no arranca (IT-1251).
    /// </summary>
    public const int LimiteDeLote = 1024 * 1024;

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(LimiteDeCuerpo);
        grupo.MapPost("/alta", AltaAsync).WithMetadata(limite);
        grupo.MapPost("/desafios", DesafiarAsync).WithMetadata(limite);
        grupo.MapPost("/accesos", AccederAsync).WithMetadata(limite);

        // SYN-02 (IT-411): el token del enlace va en la cabecera Authorization (Bearer); la identidad sale del enlace, nunca del cuerpo.
        // SPEC-SYN-002 §12: tope fijo de la ruta; BytesPorLote, que corta dentro de EventosAsync, nunca lo pasa. Mismo valor que linea-base y conciliaciones.
        grupo.MapPost("/eventos", EventosAsync).WithMetadata(new RequestSizeLimitAttribute(LimiteDeLote));
        grupo.MapPost("/latido", LatidoAsync).WithMetadata(limite);

        // SYN-04 (IT-430): línea base «adoptar» y conciliación diaria (SPEC-SYN-002 §7.1, §8.6, §8.10). Mismo token del enlace. Las partes pueden ser grandes.
        grupo.MapPost("/linea-base", (HttpContext http, VerificarTokenDeEnlace v, TopeDeLlamadasDelEnlace t, LineaBaseEnElCentral c, CancellationToken ct) =>
            ConLineaBaseAsync<AperturaDeLineaBase>(http, v, t, (i, p) => c.AbrirAsync(i, p, ct), ct)).WithMetadata(new RequestSizeLimitAttribute(1024 * 1024));
        grupo.MapPut("/linea-base/{id:guid}/partes/{n:int}", (Guid id, int n, HttpContext http, VerificarTokenDeEnlace v, TopeDeLlamadasDelEnlace t, LineaBaseEnElCentral c, CancellationToken ct) =>
            ConLineaBaseAsync<ParteDeLineaBase>(http, v, t, (i, p) => c.RecibirParteAsync(i, id, n, p, ct), ct)).WithMetadata(new RequestSizeLimitAttribute(LimiteDeParte));
        grupo.MapPost("/linea-base/{id:guid}/cerrar", (Guid id, HttpContext http, VerificarTokenDeEnlace v, TopeDeLlamadasDelEnlace t, LineaBaseEnElCentral c, CancellationToken ct) =>
            ConLineaBaseAsync<object>(http, v, t, (i, _) => c.CerrarAsync(i, id, ct), ct, leerCuerpo: false)).WithMetadata(limite);
        grupo.MapPost("/conciliaciones", (HttpContext http, VerificarTokenDeEnlace v, TopeDeLlamadasDelEnlace t, RecibirConciliacion c, CancellationToken ct) =>
            ConLineaBaseAsync<ConciliacionDeSucursal>(http, v, t, (i, p) => c.EjecutarAsync(i, p, ct), ct)).WithMetadata(new RequestSizeLimitAttribute(1024 * 1024));

        // SYN-05 (IT-503): versiones completas (SPEC-SYN-002 §7.1, §8.5). Índice firmado y partes, solo de la empresa del enlace; la sucursal reanuda por parte.
        grupo.MapGet("/versiones/{ambito}/{numero:long}", (string ambito, long numero, HttpContext http, VerificarTokenDeEnlace v, TopeDeLlamadasDelEnlace t, ServirVersion c, CancellationToken ct) =>
            ConLineaBaseAsync<object>(http, v, t, (i, _) => c.IndiceAsync(i, ambito, numero, ct), ct, leerCuerpo: false));
        grupo.MapGet("/versiones/{ambito}/{numero:long}/partes/{n:int}", (string ambito, long numero, int n, HttpContext http, VerificarTokenDeEnlace v, TopeDeLlamadasDelEnlace t, ServirVersion c, CancellationToken ct) =>
            ConLineaBaseAsync<object>(http, v, t, (i, _) => c.ParteAsync(i, ambito, numero, n, ct), ct, leerCuerpo: false));

        // SYN-06 (IT-584): flujo de cambios hacia la sucursal y resultado de las órdenes (SPEC-SYN-002 §7.1, §8.8, §10). Solo de la sucursal del token.
        grupo.MapGet("/cambios", (long? desde, int? limite, HttpContext http, VerificarTokenDeEnlace v, TopeDeLlamadasDelEnlace t, ServirCambios c, CancellationToken ct) =>
            ConLineaBaseAsync<object>(http, v, t, (i, _) => c.EjecutarAsync(i, desde, limite, ct), ct, leerCuerpo: false));
        // IT-962 (regla 11): sin .Idempotente() a propósito; es idempotente por naturaleza: la repetición del mismo estado responde igual sin otra bitácora y otro estado sobre una orden terminada es 409 (IdempotenciaDelEnlaceYEmergenciaPruebas).
        grupo.MapPost("/ordenes/{id:guid}/resultado", (Guid id, HttpContext http, VerificarTokenDeEnlace v, TopeDeLlamadasDelEnlace t, RecibirResultadoDeOrden c, CancellationToken ct) =>
            ConLineaBaseAsync<Plataforma.Core.Contratos.ResultadoDeOrden>(http, v, t, (i, p) => c.EjecutarAsync(i, id, p, ct), ct)).WithMetadata(limite);

        // SYN-02 §8.9 punto 3 (IT-643): lo que la sucursal perdió al restaurar un respaldo. Solo lee, solo de la sucursal del token.
        grupo.MapGet("/recuperacion", (int? epoca, long? secuencia, int? limite, HttpContext http, VerificarTokenDeEnlace v, TopeDeLlamadasDelEnlace t, ServirRecuperacion c, CancellationToken ct) =>
            ConLineaBaseAsync<object>(http, v, t, (i, _) => c.EjecutarAsync(i, epoca, secuencia, limite, ct), ct, leerCuerpo: false));
    }

    /// <summary>Tope del cuerpo de una parte de la línea base (descomprimido). Parámetro técnico: los exportadores parten sus bloques por debajo.</summary>
    public const long LimiteDeParte = 64L * 1024 * 1024;

    private static async Task<IResult> ConLineaBaseAsync<T>(
        HttpContext http, VerificarTokenDeEnlace verificar, TopeDeLlamadasDelEnlace topeDeLlamadas, Func<IdentidadDelEnlace, T, Task<RespuestaDeLineaBase>> caso,
        CancellationToken cancelacion, bool leerCuerpo = true)
        where T : class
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

        T? peticion = null;
        if (leerCuerpo)
        {
            // Un charset que .NET no reconoce es una petición mal formada (IT-1420, como IT-1261). Se usa tal como llega, igual que al leer el cuerpo.
            if (http.Request.GetTypedHeaders().ContentType is { Charset: { HasValue: true } charset })
            {
                try
                {
                    _ = System.Text.Encoding.GetEncoding(charset.Value);
                }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
                {
                    return RutasComunes.PeticionMalFormada(http);
                }
            }

            try
            {
                peticion = await http.Request.ReadFromJsonAsync<T>(RutasComunes.OpcionesJson, cancelacion);
            }
            catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
            {
                // El tope de la ruta, como en EventosAsync: lo lanza Kestrel o el descompresor (IT-1251).
                return LoteExcedeElTope(http);
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidDataException)
            {
                // JSON mal formado o cuerpo gzip dañado.
                peticion = null;
            }

            if (peticion is null)
            {
                return RutasComunes.PeticionMalFormada(http);
            }
        }

        var respuesta = await caso(identidad, peticion!);
        if (respuesta.Rechazo is not { } rechazo)
        {
            return RutasComunes.Json(respuesta.Valor!);
        }

        var tipo = rechazo.Estado switch
        {
            StatusCodes.Status400BadRequest => RutasComunes.TipoPeticion,
            StatusCodes.Status404NotFound => RutasComunes.TipoNoEncontrado,
            StatusCodes.Status409Conflict => RutasComunes.TipoConflicto,
            _ => RutasComunes.TipoRegla,
        };
        return Results.Json(
            new { tipo, codigo = rechazo.Error.Codigo, mensaje = rechazo.Error.Mensaje, detalle = rechazo.Error.Detalle, correlacion = http.Response.Headers["X-Correlacion"].ToString(), diferencias = rechazo.Diferencias },
            RutasComunes.OpcionesJson, statusCode: rechazo.Estado);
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
        try
        {
            int leidos;
            while ((leidos = await http.Request.Body.ReadAsync(bufer, cancelacion)) > 0)
            {
                if (cuerpo.Length + leidos > tope)
                {
                    return LoteExcedeElTope(http);
                }

                cuerpo.Write(bufer, 0, leidos);
            }
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            // El tope de la ruta: lo lanza Kestrel por lo que llega de la red, o el descompresor por lo ya descomprimido (IT-1251).
            return LoteExcedeElTope(http);
        }
        catch (InvalidDataException)
        {
            // Cuerpo gzip dañado.
            return RutasComunes.PeticionMalFormada(http);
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

    /// <summary>413 del lote (§7.1): la sucursal lo parte a la mitad. Es la misma respuesta para el tope de la ruta y para <c>BytesPorLote</c>.</summary>
    private static IResult LoteExcedeElTope(HttpContext http) =>
        RutasComunes.Error(http, StatusCodes.Status413PayloadTooLarge, RutasComunes.TipoPeticion, ErroresSincronizacion.PeticionMalFormada(), "lote_excede_el_tope");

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

        var resultado = await caso.EjecutarAsync(identidad, latido, cancelacion);
        if (resultado.Respuesta is { } respuesta)
        {
            return RutasComunes.Json(respuesta);
        }

        // Época menor o salto de época (IT-618, §8.9): 409 syn.lote.epoca con la vigente, sin órdenes ni cambios.
        var rechazo = resultado.Rechazo!;
        return Results.Json(
            new ErrorDeLote(RutasComunes.TipoConflicto, rechazo.Error.Codigo, rechazo.Error.Mensaje, http.Response.Headers["X-Correlacion"].ToString(), null, rechazo.EpocaVigente),
            RutasComunes.OpcionesJson, statusCode: rechazo.Estado);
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
            new ComandoDeAltaDeEnlace(peticion.Codigo, clave?.Kty, clave?.Crv, clave?.X, clave?.Y, peticion.Version, OrigenDe(http), peticion.Identidad), cancelacion);
        return respuesta.Valor is { } alta
            ? RutasComunes.Json(alta, StatusCodes.Status201Created)
            : RutasComunes.Error(http, StatusCodes.Status422UnprocessableEntity, RutasComunes.TipoRegla, respuesta.Rechazo?.Error ?? ErroresSincronizacion.AltaNoValida());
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
