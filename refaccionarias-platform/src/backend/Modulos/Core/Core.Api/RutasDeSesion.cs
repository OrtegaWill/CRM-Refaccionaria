using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Api;

internal sealed record PeticionDeInicio(string? NombreAcceso, string? Contrasena);

internal sealed record PeticionDeRenovacion(string? TokenRenovacion);

internal sealed record PeticionDeContrasena(string? ContrasenaActual, string? ContrasenaNueva);

internal sealed record RespuestaDeTokens(
    string TipoToken, string TokenAcceso, DateTimeOffset AccesoVenceEn, string TokenRenovacion, DateTimeOffset RenovacionVenceEn)
{
    public static RespuestaDeTokens De(TokensDeSesion t) => new("Bearer", t.TokenAcceso, t.AccesoVenceEn, t.TokenRenovacion, t.RenovacionVenceEn);
}

internal sealed record RespuestaDeInicio(Guid SesionId, Guid UsuarioId, Guid SucursalId, bool DebeCambiarContrasena, RespuestaDeTokens Tokens);

/// <summary>Los permisos de la sesión: nunca viajan en el token (ADR-010), se piden a esta ruta.</summary>
internal sealed record RespuestaDePermisos(IReadOnlyList<PermisoConcedido> Permisos);

/// <summary>
/// Rutas de sesión (catalogo-api: /core/sesiones). Iniciar y renovar van <c>.SinSesion()</c>: verifican ellas mismas la terminal,
/// porque dejan el rechazo en el historial de accesos. Cerrar sesión, consultar los permisos propios y cambiar la contraseña
/// exigen sesión válida y pasan por el canal de peticiones; las tres siguen disponibles mientras el usuario deba cambiar su
/// contraseña (FR-CORE-005). Ninguna respuesta lleva contraseñas, resúmenes ni motivos internos.
/// </summary>
internal static class RutasDeSesion
{
    public const string EncabezadoDispositivo = "X-Dispositivo";

    /// <summary>Tipos de error de las respuestas 400, 401 y 403.</summary>
    public const string TipoPeticion = RutasComunes.TipoPeticion;
    public const string TipoAutenticacion = RutasComunes.TipoAutenticacion;
    public const string TipoAcceso = RutasComunes.TipoAcceso;

    private const int LimiteDeCuerpo = 4 * 1024;

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        grupo.MapPost("/sesiones", IniciarAsync).SinSesion().WithMetadata(new RequestSizeLimitAttribute(LimiteDeCuerpo));
        grupo.MapPost("/sesiones/renovar", RenovarAsync).SinSesion().WithMetadata(new RequestSizeLimitAttribute(LimiteDeCuerpo));
        grupo.MapDelete("/sesiones", CerrarAsync).ConSesion(permiteConCambioDeContrasenaPendiente: true);
        grupo.MapGet("/sesiones/permisos", PermisosAsync).ConSesion(permiteConCambioDeContrasenaPendiente: true);
        grupo.MapPost("/sesiones/contrasena", CambiarContrasenaAsync).ConSesion(permiteConCambioDeContrasenaPendiente: true)
            .WithMetadata(new RequestSizeLimitAttribute(LimiteDeCuerpo));
    }

    private static async Task<IResult> IniciarAsync(HttpContext http, IniciarSesion caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeInicio>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.EjecutarAsync(
            new ComandoDeInicio(peticion.NombreAcceso, peticion.Contrasena, Dispositivo(http)), cancelacion);
        var inicio = resultado.Valor;
        return inicio.Rechazo switch
        {
            RechazoDeInicio.Ninguno => SinAlmacenar(
                http,
                RutasComunes.Json(new RespuestaDeInicio(
                    inicio.Sesion!.SesionId,
                    inicio.Sesion.UsuarioId,
                    inicio.Sesion.SucursalId,
                    inicio.Sesion.DebeCambiarContrasena,
                    RespuestaDeTokens.De(inicio.Sesion.Tokens)))),
            RechazoDeInicio.Dispositivo => RutasComunes.Error(http, StatusCodes.Status403Forbidden, TipoAcceso, ErroresCore.DispositivoNoAutorizado()),
            _ => RutasComunes.Error(http, StatusCodes.Status401Unauthorized, TipoAutenticacion, ErroresCore.CredencialesOAccesoNoValidos()),
        };
    }

    private static async Task<IResult> RenovarAsync(HttpContext http, RenovarSesion caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeRenovacion>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var renovacion = (await caso.EjecutarAsync(peticion.TokenRenovacion, Dispositivo(http), cancelacion)).Valor;
        return renovacion.Rechazo switch
        {
            RechazoDeRenovacion.Ninguno => SinAlmacenar(http, RutasComunes.Json(RespuestaDeTokens.De(renovacion.Tokens!))),
            RechazoDeRenovacion.Dispositivo => RutasComunes.Error(http, StatusCodes.Status403Forbidden, TipoAcceso, ErroresCore.DispositivoNoAutorizado()),
            _ => RutasComunes.Error(http, StatusCodes.Status401Unauthorized, TipoAutenticacion, ErroresCore.SesionNoValida()),
        };
    }

    private static async Task<IResult> CerrarAsync(
        HttpContext http, IContextoOperacion contexto, CerrarSesion cerrar, CancellationToken cancelacion)
    {
        var cierre = await cerrar.EjecutarAsync(contexto.SesionRequerida, cancelacion);
        // Cualquier fallo del cierre (la sesión ya no existe o cambió a la vez) responde lo mismo que una sesión no válida: ni 409 ni 500.
        return cierre.EsCorrecto
            ? Results.NoContent()
            : RutasComunes.Error(http, StatusCodes.Status401Unauthorized, TipoAutenticacion, ErroresCore.SesionNoValida());
    }

    private static async Task<IResult> PermisosAsync(IPermisos permisos, CancellationToken cancelacion) =>
        RutasComunes.Json(new RespuestaDePermisos((await permisos.DeLaSesionAsync(cancelacion)).Concedidos));

    private static async Task<IResult> CambiarContrasenaAsync(
        HttpContext http, IContextoOperacion contexto, CambiarContrasena caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeContrasena>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var sesion = contexto.SesionRequerida;
        var resultado = await caso.EjecutarAsync(
            sesion.OrganizacionId,
            sesion.UsuarioId,
            sesion.SesionId,
            peticion.ContrasenaActual,
            peticion.ContrasenaNueva,
            RutasComunes.Origen(sesion),
            cancelacion);
        if (!resultado.EsCorrecto)
        {
            return RutasComunes.ErrorDeRegla(http, resultado.Error!);
        }

        return resultado.Valor switch
        {
            ResultadoDeCambioDeContrasena.Cambiada => Results.NoContent(),
            ResultadoDeCambioDeContrasena.ContrasenaActualIncorrecta => RutasComunes.Error(
                http,
                StatusCodes.Status422UnprocessableEntity,
                RutasComunes.TipoRegla,
                new ErrorRegla("core.usuario.contrasena_actual_incorrecta", "La contraseña actual no coincide (FR-CORE-005).")),
            _ => RutasComunes.Error(
                http,
                StatusCodes.Status422UnprocessableEntity,
                RutasComunes.TipoRegla,
                new ErrorRegla("core.usuario.bloqueo_temporal", "La cuenta está bloqueada de forma temporal; intente más tarde (SPEC-CORE-001 §8).")),
        };
    }

    private static string? Dispositivo(HttpContext http) =>
        http.Request.Headers.TryGetValue(EncabezadoDispositivo, out var valores) ? valores.ToString() : null;

    private static IResult SinAlmacenar(HttpContext http, IResult resultado)
    {
        http.Response.Headers.CacheControl = "no-store";
        return resultado;
    }
}
