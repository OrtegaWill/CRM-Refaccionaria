using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Api;

internal sealed record PeticionDeInicio(string? NombreAcceso, string? Contrasena, PruebaDePosesion? Dispositivo);

internal sealed record PeticionDeRenovacion(string? TokenRenovacion, PruebaDePosesion? Dispositivo);

internal sealed record PeticionDeContrasena(string? ContrasenaActual, string? ContrasenaNueva);

internal sealed record PeticionDeVerificacion(string? Contrasena);

/// <summary>El error de catalogo-api §1 con el campo adicional <c>intentosRestantes</c> (DEC-088, b).</summary>
internal sealed record CuerpoDeErrorConIntentos(
    string Tipo, string Codigo, string Mensaje, IReadOnlyList<DetalleError> Detalle, string Correlacion, int IntentosRestantes);

internal sealed record RespuestaDeTokens(
    string TipoToken, string TokenAcceso, DateTimeOffset AccesoVenceEn, string TokenRenovacion, DateTimeOffset RenovacionVenceEn)
{
    public static RespuestaDeTokens De(TokensDeSesion t) => new("Bearer", t.TokenAcceso, t.AccesoVenceEn, t.TokenRenovacion, t.RenovacionVenceEn);
}

internal sealed record RespuestaDeInicio(Guid SesionId, Guid UsuarioId, Guid SucursalId, bool DebeCambiarContrasena, RespuestaDeTokens Tokens);

/// <summary>Los permisos de la sesión: nunca viajan en el token (ADR-010), se piden a esta ruta.</summary>
/// <param name="Permisos">Los permisos concedidos.</param>
/// <param name="ModulosDeLaPc">
/// Códigos de los módulos que admite el tipo de la PC de la sesión, o <c>["*"]</c> si admite todos (DEC-125 punto 3). CORE y SYN no aparecen.
/// Una PC que SYN no conoce solo llega aquí si es la terminal de desarrollo, que el canal admite en todo: <c>["*"]</c>.
/// </param>
internal sealed record RespuestaDePermisos(IReadOnlyList<PermisoConcedido> Permisos, IReadOnlyList<string> ModulosDeLaPc);

/// <summary>La empresa de la sesión (id y nombre) y su sucursal activa (id, código y nombre); nada más (IT-492).</summary>
internal sealed record RespuestaDeContexto(RespuestaDeEmpresaDelContexto Empresa, RespuestaDeSucursalDelContexto Sucursal);

internal sealed record RespuestaDeEmpresaDelContexto(Guid Id, string Nombre);

internal sealed record RespuestaDeSucursalDelContexto(Guid Id, string Codigo, string Nombre, string ZonaHoraria);

/// <summary>
/// Rutas de sesión (catalogo-api: /core/sesiones). Iniciar y renovar van <c>.SinSesion()</c>: verifican ellas mismas la terminal,
/// porque dejan el rechazo en el historial de accesos. Cerrar sesión, consultar los permisos propios y cambiar la contraseña
/// exigen sesión válida y pasan por el canal de peticiones; verificar la contraseña (sin abrir sesión nueva) también. Las cuatro
/// siguen disponibles mientras el usuario deba cambiar su contraseña (FR-CORE-005). Ninguna respuesta lleva contraseñas, resúmenes ni motivos internos.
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
        grupo.MapDelete("/sesiones", CerrarAsync).ConSesion(permiteConCambioDeContrasenaPendiente: true)
            .WithMetadata(new RequestSizeLimitAttribute(RutasComunes.LimiteDeCuerpo));
        grupo.MapGet("/sesiones/permisos", PermisosAsync).ConSesion(permiteConCambioDeContrasenaPendiente: true);
        grupo.MapGet("/sesiones/contexto", ContextoAsync).ConSesion(permiteConCambioDeContrasenaPendiente: true);
        grupo.MapPost("/sesiones/verificar", VerificarAsync).ConSesion(permiteConCambioDeContrasenaPendiente: true)
            .WithMetadata(new RequestSizeLimitAttribute(LimiteDeCuerpo));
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
            new ComandoDeInicio(peticion.NombreAcceso, peticion.Contrasena, Dispositivo(http), peticion.Dispositivo, Huella(http)), cancelacion);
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
            RechazoDeInicio.Dispositivo => RutasComunes.Error(http, StatusCodes.Status403Forbidden, TipoAcceso, ErroresCore.DispositivoNoAutorizado(), inicio.MotivoDeDispositivo),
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

        var renovacion = (await caso.EjecutarAsync(peticion.TokenRenovacion, Dispositivo(http), peticion.Dispositivo, Huella(http), cancelacion)).Valor;
        return renovacion.Rechazo switch
        {
            RechazoDeRenovacion.Ninguno => SinAlmacenar(http, RutasComunes.Json(RespuestaDeTokens.De(renovacion.Tokens!))),
            RechazoDeRenovacion.Dispositivo => RutasComunes.Error(http, StatusCodes.Status403Forbidden, TipoAcceso, ErroresCore.DispositivoNoAutorizado(), renovacion.MotivoDeDispositivo),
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

    private static async Task<IResult> PermisosAsync(IPermisos permisos, IContextoOperacion contexto, IServiceProvider servicios, CancellationToken cancelacion)
    {
        var concedidos = (await permisos.DeLaSesionAsync(cancelacion)).Concedidos;
        var modulos = servicios.GetService<IAdmisionDeModulosPorDispositivo>() is { } admision
            ? await admision.ModulosAdmitidosAsync(contexto.SesionRequerida.DispositivoId, cancelacion)
            : [];
        IReadOnlyList<string> lista = modulos is null || modulos.Contains("*")
            ? ["*"]
            : [.. modulos.Where(m => m is not ("core" or "syn")).Order(StringComparer.Ordinal)];
        return RutasComunes.Json(new RespuestaDePermisos(concedidos, lista));
    }

    /// <summary>La empresa y la sucursal salen de la sesión, nunca de la petición (BR-CORE-001, BR-CORE-002): lo que el cliente mande se ignora. Sin permiso.</summary>
    private static async Task<IResult> ContextoAsync(HttpContext http, IContextoOperacion contexto, ConsultarContextoDeSesion caso, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var resultado = await caso.EjecutarAsync(sesion.EmpresaId, sesion.SucursalId, cancelacion);
        if (!resultado.EsCorrecto)
        {
            return RutasComunes.Error(http, StatusCodes.Status404NotFound, RutasComunes.TipoNoEncontrado, resultado.Error!);
        }

        var c = resultado.Valor;
        return RutasComunes.Json(new RespuestaDeContexto(
            new RespuestaDeEmpresaDelContexto(c.Empresa.Id, c.Empresa.Nombre), new RespuestaDeSucursalDelContexto(c.Sucursal.Id, c.Sucursal.Codigo, c.Sucursal.Nombre, c.Sucursal.ZonaHoraria)));
    }

    private static async Task<IResult> CambiarContrasenaAsync(
        HttpContext http, IContextoOperacion contexto, CambiarContrasena caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeContrasena>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.EjecutarAsync(contexto.SesionRequerida, peticion.ContrasenaActual, peticion.ContrasenaNueva, cancelacion);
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

    /// <summary>
    /// Verifica la contraseña del usuario de la sesión sin abrir otra (DEC-088, b): 204 si es correcta; si no, el 401 de siempre
    /// con los intentos que quedan. Cuenta para el bloqueo igual que el inicio de sesión.
    /// </summary>
    private static async Task<IResult> VerificarAsync(
        HttpContext http, IContextoOperacion contexto, VerificarContrasena caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeVerificacion>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.EjecutarAsync(contexto.SesionRequerida, peticion.Contrasena, cancelacion);
        if (!resultado.EsCorrecto)
        {
            return RutasComunes.Error(http, StatusCodes.Status401Unauthorized, TipoAutenticacion, ErroresCore.SesionNoValida());
        }

        if (resultado.Valor.Correcta)
        {
            return Results.NoContent();
        }

        var error = ErroresCore.CredencialesOAccesoNoValidos();
        http.Response.Headers.CacheControl = "no-store";
        return Results.Json(
            new CuerpoDeErrorConIntentos(
                TipoAutenticacion, error.Codigo, error.Mensaje, error.Detalle, http.Response.Headers["X-Correlacion"].ToString(), resultado.Valor.IntentosRestantes),
            RutasComunes.OpcionesJson,
            statusCode: StatusCodes.Status401Unauthorized);
    }

    private static string? Dispositivo(HttpContext http) =>
        http.Request.Headers.TryGetValue(EncabezadoDispositivo, out var valores) ? valores.ToString() : null;

    /// <summary>La huella sale solo del certificado de la conexión TLS (ADR-018, decisión 3): nunca de un encabezado ni del cuerpo.</summary>
    private static HuellaDeConexion? Huella(HttpContext http) => HuellaDeConexion.DeCertificado(http.Connection.ClientCertificate);

    private static IResult SinAlmacenar(HttpContext http, IResult resultado)
    {
        http.Response.Headers.CacheControl = "no-store";
        return resultado;
    }
}
