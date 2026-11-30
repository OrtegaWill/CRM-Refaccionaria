using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Api;

/// <summary>Cuerpo de error de catalogo-api §1.</summary>
internal sealed record CuerpoDeError(string Tipo, string Codigo, string Mensaje, IReadOnlyList<DetalleError> Detalle, string Correlacion);

internal sealed record PeticionDeInicio(string? NombreAcceso, string? Contrasena);

internal sealed record PeticionDeRenovacion(string? TokenRenovacion);

internal sealed record RespuestaDeTokens(
    string TipoToken, string TokenAcceso, DateTimeOffset AccesoVenceEn, string TokenRenovacion, DateTimeOffset RenovacionVenceEn)
{
    public static RespuestaDeTokens De(TokensDeSesion t) => new("Bearer", t.TokenAcceso, t.AccesoVenceEn, t.TokenRenovacion, t.RenovacionVenceEn);
}

internal sealed record RespuestaDeInicio(Guid SesionId, Guid UsuarioId, Guid SucursalId, bool DebeCambiarContrasena, RespuestaDeTokens Tokens);

/// <summary>
/// Rutas de sesión (catalogo-api: /core/sesiones). Van sin permiso porque aún no existe el canal de peticiones que lo evalúa
/// (paso 4): cada una valida lo que necesita. Ninguna respuesta lleva contraseñas, resúmenes ni motivos internos.
/// </summary>
internal static class RutasDeSesion
{
    public const string EncabezadoDispositivo = "X-Dispositivo";

    /// <summary>Tipos de error de las respuestas 400, 401 y 403; el catálogo de API los define solo para 422, 428 y 500.</summary>
    public const string TipoPeticion = "peticion-mal-formada";
    public const string TipoAutenticacion = "autenticacion";
    public const string TipoAcceso = "acceso-denegado";

    private const int LimiteDeCuerpo = 4 * 1024;

    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        grupo.MapPost("/sesiones", IniciarAsync).SinSesion().WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(LimiteDeCuerpo));
        grupo.MapPost("/sesiones/renovar", RenovarAsync).SinSesion().WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(LimiteDeCuerpo));
        grupo.MapDelete("/sesiones", CerrarAsync).SinSesion();
    }

    private static async Task<IResult> IniciarAsync(HttpContext http, IniciarSesion caso, CancellationToken cancelacion)
    {
        var peticion = await LeerAsync<PeticionDeInicio>(http, cancelacion);
        if (peticion is null)
        {
            return PeticionMalFormada(http);
        }

        var resultado = await caso.EjecutarAsync(
            new ComandoDeInicio(peticion.NombreAcceso, peticion.Contrasena, Dispositivo(http)), cancelacion);
        var inicio = resultado.Valor;
        return inicio.Rechazo switch
        {
            RechazoDeInicio.Ninguno => SinAlmacenar(
                http,
                Results.Json(
                    new RespuestaDeInicio(
                        inicio.Sesion!.SesionId,
                        inicio.Sesion.UsuarioId,
                        inicio.Sesion.SucursalId,
                        inicio.Sesion.DebeCambiarContrasena,
                        RespuestaDeTokens.De(inicio.Sesion.Tokens)),
                    OpcionesJson)),
            RechazoDeInicio.Dispositivo => Error(http, StatusCodes.Status403Forbidden, TipoAcceso, ErroresCore.DispositivoNoAutorizado()),
            _ => Error(http, StatusCodes.Status401Unauthorized, TipoAutenticacion, ErroresCore.CredencialesOAccesoNoValidos()),
        };
    }

    private static async Task<IResult> RenovarAsync(HttpContext http, RenovarSesion caso, CancellationToken cancelacion)
    {
        var peticion = await LeerAsync<PeticionDeRenovacion>(http, cancelacion);
        if (peticion is null)
        {
            return PeticionMalFormada(http);
        }

        var renovacion = (await caso.EjecutarAsync(peticion.TokenRenovacion, Dispositivo(http), cancelacion)).Valor;
        return renovacion.Rechazo switch
        {
            RechazoDeRenovacion.Ninguno => SinAlmacenar(http, Results.Json(RespuestaDeTokens.De(renovacion.Tokens!), OpcionesJson)),
            RechazoDeRenovacion.Dispositivo => Error(http, StatusCodes.Status403Forbidden, TipoAcceso, ErroresCore.DispositivoNoAutorizado()),
            _ => Error(http, StatusCodes.Status401Unauthorized, TipoAutenticacion, ErroresCore.SesionNoValida()),
        };
    }

    private static async Task<IResult> CerrarAsync(HttpContext http, ValidarSesion validar, CerrarSesion cerrar, CancellationToken cancelacion)
    {
        var valida = await validar.EjecutarAsync(TokenDeAcceso(http), cancelacion);
        if (!valida.EsCorrecto)
        {
            return Error(http, StatusCodes.Status401Unauthorized, TipoAutenticacion, valida.Error!);
        }

        var cierre = await cerrar.EjecutarAsync(valida.Valor, cancelacion);
        // Cualquier fallo del cierre (la sesión ya no existe o cambió a la vez) responde lo mismo que una sesión no válida: ni 409 ni 500.
        return cierre.EsCorrecto
            ? Results.NoContent()
            : Error(http, StatusCodes.Status401Unauthorized, TipoAutenticacion, ErroresCore.SesionNoValida());
    }

    private static string? Dispositivo(HttpContext http) =>
        http.Request.Headers.TryGetValue(EncabezadoDispositivo, out var valores) ? valores.ToString() : null;

    private static string? TokenDeAcceso(HttpContext http)
    {
        const string Esquema = "Bearer ";
        var encabezado = http.Request.Headers.Authorization.ToString();
        return encabezado.StartsWith(Esquema, StringComparison.OrdinalIgnoreCase) ? encabezado[Esquema.Length..].Trim() : null;
    }

    private static async Task<T?> LeerAsync<T>(HttpContext http, CancellationToken cancelacion)
        where T : class
    {
        if (!http.Request.HasJsonContentType())
        {
            return null;
        }

        try
        {
            return await http.Request.ReadFromJsonAsync<T>(OpcionesJson, cancelacion);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (BadHttpRequestException)
        {
            return null;
        }
    }

    private static IResult SinAlmacenar(HttpContext http, IResult resultado)
    {
        http.Response.Headers.CacheControl = "no-store";
        return resultado;
    }

    private static IResult PeticionMalFormada(HttpContext http) =>
        Error(http, StatusCodes.Status400BadRequest, TipoPeticion, new ErrorRegla("core.peticion_mal_formada", "El cuerpo de la petición no tiene la forma esperada."));

    private static IResult Error(HttpContext http, int estado, string tipo, ErrorRegla error)
    {
        var correlacion = http.Response.Headers["X-Correlacion"].ToString();
        return Results.Json(new CuerpoDeError(tipo, error.Codigo, error.Mensaje, error.Detalle, correlacion), OpcionesJson, statusCode: estado);
    }
}
