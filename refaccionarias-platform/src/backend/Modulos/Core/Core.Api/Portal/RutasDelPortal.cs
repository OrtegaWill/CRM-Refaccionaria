using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Core.Dominio.Portal;

namespace Plataforma.Core.Api.Portal;

internal sealed record PeticionDeEntrada(string? Correo, string? Contrasena);

internal sealed record PeticionDeSegundoFactor(string? Codigo, string? CodigoRecuperacion);

internal sealed record PeticionDeAceptacion(string? Codigo, string? Nombre, string? Contrasena);

internal sealed record PeticionDeInvitacion(string? Correo);

internal sealed record PeticionDeFactor(string? Nombre);

internal sealed record PeticionDeConfirmacionDeFactor(string? Codigo);

/// <summary>Qué tan completa debe estar la sesión del portal para una ruta (§8.2, §8.3).</summary>
public enum NivelDeSesionDePortal
{
    /// <summary>Basta la contraseña: pasar el segundo factor y salir.</summary>
    Contrasena,

    /// <summary>Con segundo factor.</summary>
    Completa,

    /// <summary>Con segundo factor repetido hace poco: acciones delicadas y «mis sesiones y factores».</summary>
    Reciente,
}

/// <summary>
/// Rutas de acceso del portal central (SPEC-SYN-003 §6; IT-586), bajo <c>/api/v1/portal</c>. Solo las mapea el anfitrión central. La sesión va en la cookie
/// <c>__Host-portal</c> (<c>Secure</c>, <c>HttpOnly</c>, <c>SameSite=Strict</c>); toda escritura con sesión exige además la marca en <c>X-Marca-Portal</c>. Ninguna
/// respuesta se guarda en caché. Entrar y aceptar una invitación van sin sesión: el código de un solo uso y los límites las protegen, no la clave de
/// idempotencia (no crean un documento de negocio).
/// </summary>
public static class RutasDelPortal
{
    public const string RutaBase = "/api/v1/portal";
    public const string Cookie = "__Host-portal";
    public const string EncabezadoMarca = "X-Marca-Portal";
    private const int LimiteDeCuerpo = 4 * 1024;
    private const int LimiteDeBorrado = 1024;
    private const string ClaveDeSesion = "portal.sesion";

    /// <summary>Servicios del portal: solo el central los registra. Sin las dos llaves el central no arranca (<c>ValidateOnStart</c>, IT-606).</summary>
    public static void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
        servicios.AddOptions<OpcionesDelPortal>()
            .Bind(configuracion.GetSection(OpcionesDelPortal.Seccion))
            .Validate(o => o.LlavesValidas(), OpcionesDelPortal.MensajeSinLlaves)
            .ValidateOnStart();
        servicios.AddScoped<LimitesDelPortal>();
        servicios.AddScoped<IntentosDeAcceso>();
        servicios.AddScoped<CrearOperador>();
        servicios.AddScoped<AceptarInvitacion>();
        servicios.AddScoped<EntrarAlPortal>();
        servicios.AddScoped<ConfirmarSegundoFactor>();
        servicios.AddScoped<LeerSesionDePortal>();
        servicios.AddScoped<SesionesDelPortal>();
        servicios.AddScoped<FactoresDelPortal>();

        // Alcance y aislamiento (§8.5; IT-614): una sola pieza por petición, que también responde a los demás módulos por sus contratos.
        servicios.AddScoped<AlcanceDelPortal>();
        servicios.AddScoped<IPermisosDelPortal>(s => s.GetRequiredService<AlcanceDelPortal>());
        servicios.AddScoped<ISesionDePortalActual>(s => s.GetRequiredService<AlcanceDelPortal>());
        servicios.AddScoped<InvitarAdministrador>();
        servicios.AddScoped<ListarInvitaciones>();
        servicios.AddScoped<CancelarInvitacion>();
        servicios.AddScoped<AuditoriaDelPortal>();
    }

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        _ = grupo.AddEndpointFilter(async (contexto, siguiente) =>
        {
            contexto.HttpContext.Response.Headers.CacheControl = "no-store";
            return await siguiente(contexto);
        });
        var limite = new RequestSizeLimitAttribute(LimiteDeCuerpo);
        var limiteDeBorrado = new RequestSizeLimitAttribute(LimiteDeBorrado);
        grupo.MapPost("/sesiones", EntrarAsync).WithMetadata(limite);
        grupo.MapPost("/sesiones/segundo-factor", SegundoFactorAsync).WithMetadata(limite).AddEndpointFilter(Filtro(NivelDeSesionDePortal.Contrasena));
        grupo.MapGet("/sesiones/actual", Actual).AddEndpointFilter(Filtro(NivelDeSesionDePortal.Contrasena));
        grupo.MapDelete("/sesiones/actual", SalirAsync).WithMetadata(limiteDeBorrado).AddEndpointFilter(Filtro(NivelDeSesionDePortal.Contrasena));
        grupo.MapGet("/yo/sesiones", MisSesionesAsync).AddEndpointFilter(Filtro(NivelDeSesionDePortal.Reciente));
        grupo.MapDelete("/yo/sesiones/{id:guid}", CerrarSesionAsync).WithMetadata(limiteDeBorrado).AddEndpointFilter(Filtro(NivelDeSesionDePortal.Reciente));
        grupo.MapPost("/yo/codigos-recuperacion", CodigosAsync).WithMetadata(limite).AddEndpointFilter(Filtro(NivelDeSesionDePortal.Reciente));
        grupo.MapGet("/yo/factores", MisFactoresAsync).AddEndpointFilter(Filtro(NivelDeSesionDePortal.Reciente));
        grupo.MapPost("/yo/factores", AgregarFactorAsync).WithMetadata(limite).AddEndpointFilter(Filtro(NivelDeSesionDePortal.Reciente));
        grupo.MapPost("/yo/factores/{id:guid}/confirmar", ConfirmarFactorAsync).WithMetadata(limite).AddEndpointFilter(Filtro(NivelDeSesionDePortal.Reciente));
        grupo.MapDelete("/yo/factores/{id:guid}", QuitarFactorAsync).AddEndpointFilter(Filtro(NivelDeSesionDePortal.Reciente));
        grupo.MapPost("/invitaciones/aceptar", AceptarAsync).WithMetadata(limite);
        grupo.MapPost("/invitaciones", InvitarAsync).WithMetadata(limite).AddEndpointFilter(Filtro(NivelDeSesionDePortal.Reciente));
        grupo.MapGet("/invitaciones", ListarInvitacionesAsync).AddEndpointFilter(Filtro(NivelDeSesionDePortal.Completa));
        grupo.MapDelete("/invitaciones/{id:guid}", CancelarInvitacionAsync).WithMetadata(limiteDeBorrado).AddEndpointFilter(Filtro(NivelDeSesionDePortal.Reciente));
        var conSesion = grupo.MapGroup(string.Empty).ConSesionDePortal();
        RutasDeEmpresasDelPortal.Mapear(conSesion);
        RutasDeAuditoriaDelPortal.Mapear(conSesion);
    }

    /// <summary>
    /// Exige la sesión completa del portal (con segundo factor) a todas las rutas del grupo, o la reciente a las que llevan
    /// <see cref="ConfirmacionRecienteDelPortal"/>, y establece su alcance (D2: el anfitrión central lo aplica al grupo de cada módulo).
    /// </summary>
    public static RouteGroupBuilder ConSesionDePortal(this RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        _ = grupo.AddEndpointFilter(Filtro(NivelDeSesionDePortal.Completa));
        return grupo;
    }

    /// <summary>El contexto del portal de la petición en curso, con su alcance (solo en rutas con sesión completa).</summary>
    public static SesionDePortal? SesionDePortal(this HttpContext http) =>
        http?.RequestServices.GetRequiredService<ISesionDePortalActual>().Sesion;

    private static Func<EndpointFilterInvocationContext, EndpointFilterDelegate, ValueTask<object?>> Filtro(NivelDeSesionDePortal nivel) => async (contexto, siguiente) =>
    {
        var http = contexto.HttpContext;
        var opciones = http.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptions<OpcionesDelPortal>>().Value;
        var sesion = await http.RequestServices.GetRequiredService<LeerSesionDePortal>().EjecutarAsync(http.Request.Cookies[Cookie], http.RequestAborted);
        if (sesion is null)
        {
            return Error(http, StatusCodes.Status401Unauthorized, ErroresDelPortal.SinSesion);
        }

        if (!HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method) && !MarcaValida(http.Request.Headers[EncabezadoMarca].ToString(), sesion.ResumenMarca))
        {
            return Error(http, StatusCodes.Status403Forbidden, ErroresDelPortal.Marca);
        }

        // Nivel de esta petición en una variable propia: reasignar `nivel` cambiaría el del filtro para todas las rutas del grupo (IT-656).
        var exigido = nivel == NivelDeSesionDePortal.Completa && http.GetEndpoint()?.Metadata.GetMetadata<ConfirmacionRecienteDelPortal>() is not null
            ? NivelDeSesionDePortal.Reciente
            : nivel;

        if (exigido >= NivelDeSesionDePortal.Completa && sesion.SegundoFactorEn is null)
        {
            return Error(http, StatusCodes.Status403Forbidden, ErroresDelPortal.FaltaSegundoFactor);
        }

        var ultimo = sesion.RepetidoEn ?? sesion.SegundoFactorEn;
        var ahora = http.RequestServices.GetRequiredService<IReloj>().Ahora;
        if (exigido == NivelDeSesionDePortal.Reciente && (ultimo is null || ultimo.Value.AddMinutes(opciones.ReconfirmarMinutos) <= ahora))
        {
            return Error(http, StatusCodes.Status403Forbidden, ErroresDelPortal.Confirmar);
        }

        http.Items[ClaveDeSesion] = sesion;
        http.RequestServices.GetRequiredService<IConexionOperacion>().Auditoria.UsuarioId = sesion.UsuarioId;
        if (exigido >= NivelDeSesionDePortal.Completa)
        {
            _ = await http.RequestServices.GetRequiredService<AlcanceDelPortal>().EstablecerAsync(sesion, http.RequestAborted);
        }

        return await siguiente(contexto);
    };

    private static bool MarcaValida(string marca, byte[] resumen) =>
        TokenOpaco.TieneForma(marca) && CryptographicOperations.FixedTimeEquals(TokenOpaco.Resumir(marca), resumen);

    private static async Task<IResult> EntrarAsync(HttpContext http, EntrarAlPortal caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeEntrada>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.EjecutarAsync(peticion.Correo, peticion.Contrasena, Origen(http), Navegador(http), cancelacion);
        return Entrada(http, resultado, ErroresDelPortal.AccesoRechazado);
    }

    private static async Task<IResult> SegundoFactorAsync(HttpContext http, ConfirmarSegundoFactor caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeSegundoFactor>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var sesion = (SesionDePortalLeida)http.Items[ClaveDeSesion]!;
        var resultado = await caso.EjecutarAsync(sesion, peticion.Codigo, peticion.CodigoRecuperacion, Origen(http), Navegador(http), cancelacion);
        return Entrada(http, resultado, ErroresDelPortal.Codigo);
    }

    /// <summary>
    /// La sesión de la cookie, para recargar la página sin entrar de nuevo (§8.2; IT-645): marca, nivel y vencimiento. No rota la sesión, así que la marca
    /// de las otras pestañas sigue sirviendo (D1). Una sesión abierta antes de derivar la marca no la puede recuperar: 401 y se entra de nuevo (D2).
    /// </summary>
    private static IResult Actual(HttpContext http, Microsoft.Extensions.Options.IOptions<OpcionesDelPortal> opciones)
    {
        var sesion = (SesionDePortalLeida)http.Items[ClaveDeSesion]!;
        var marca = MarcaDelPortal.Derivar(opciones.Value, http.Request.Cookies[Cookie]!);
        if (!MarcaValida(marca, sesion.ResumenMarca))
        {
            return Error(http, StatusCodes.Status401Unauthorized, ErroresDelPortal.SinSesion);
        }

        var nivel = sesion.SegundoFactorEn is null ? "contrasena" : "completa";
        return RutasComunes.Json(new { marca, nivel, venceEn = sesion.VenceEn });
    }

    private static async Task<IResult> SalirAsync(HttpContext http, SesionesDelPortal caso, CancellationToken cancelacion)
    {
        _ = await caso.SalirAsync((SesionDePortalLeida)http.Items[ClaveDeSesion]!, Origen(http), Navegador(http), cancelacion);
        http.Response.Cookies.Delete(Cookie, OpcionesDeCookie());
        return Results.NoContent();
    }

    private static async Task<IResult> MisSesionesAsync(HttpContext http, SesionesDelPortal caso, CancellationToken cancelacion) =>
        RutasComunes.Json(new { elementos = await caso.ListarAsync(http.SesionDePortal()!, cancelacion) });

    private static async Task<IResult> CerrarSesionAsync(HttpContext http, Guid id, SesionesDelPortal caso, CancellationToken cancelacion)
    {
        var resultado = await caso.CerrarOtraAsync(http.SesionDePortal()!, id, cancelacion);
        return resultado.EsCorrecto ? Results.NoContent() : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> CodigosAsync(HttpContext http, SesionesDelPortal caso, CancellationToken cancelacion)
    {
        var resultado = await caso.GenerarCodigosAsync(http.SesionDePortal()!, cancelacion);
        return resultado.EsCorrecto ? RutasComunes.Json(new { codigos = resultado.Valor }) : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> MisFactoresAsync(HttpContext http, FactoresDelPortal caso, CancellationToken cancelacion) =>
        RutasComunes.Json(await caso.ListarAsync(http.SesionDePortal()!, cancelacion));

    private static async Task<IResult> AgregarFactorAsync(HttpContext http, FactoresDelPortal caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeFactor>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.AgregarAsync(http.SesionDePortal()!, peticion.Nombre, cancelacion);
        return resultado.EsCorrecto
            ? RutasComunes.Json(new { id = resultado.Valor.Id, secreto = resultado.Valor.Secreto, enlace = resultado.Valor.Enlace }, StatusCodes.Status201Created)
            : ErrorDeFactor(http, resultado.Error!);
    }

    private static async Task<IResult> ConfirmarFactorAsync(HttpContext http, Guid id, FactoresDelPortal caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeConfirmacionDeFactor>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.ConfirmarAsync(http.SesionDePortal()!, id, peticion.Codigo, cancelacion);
        return resultado.EsCorrecto ? RutasComunes.Json(resultado.Valor) : ErrorDeFactor(http, resultado.Error!);
    }

    private static async Task<IResult> QuitarFactorAsync(HttpContext http, Guid id, FactoresDelPortal caso, CancellationToken cancelacion)
    {
        var resultado = await caso.QuitarAsync(http.SesionDePortal()!, id, cancelacion);
        return resultado.EsCorrecto ? Results.NoContent() : ErrorDeFactor(http, resultado.Error!);
    }

    private static IResult ErrorDeFactor(HttpContext http, ErrorRegla error) =>
        error.Codigo is ErroresDelPortal.FactorYaConfirmado or ErroresDelPortal.FactorUltimo
            ? RutasComunes.Error(http, StatusCodes.Status409Conflict, RutasComunes.TipoConflicto, error)
            : RutasComunes.ErrorDeRegla(http, error);

    private static async Task<IResult> AceptarAsync(HttpContext http, AceptarInvitacion caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeAceptacion>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.EjecutarAsync(peticion.Codigo, peticion.Nombre, peticion.Contrasena, cancelacion);
        if (resultado.EsCorrecto)
        {
            var v = resultado.Valor;
            return RutasComunes.Json(new { usuarioId = v.UsuarioId, correo = v.Correo, secreto = v.Secreto, enlace = v.Enlace }, StatusCodes.Status201Created);
        }

        return resultado.Error!.Codigo == ErroresDelPortal.InvitacionNoValida
            ? Error(http, StatusCodes.Status404NotFound, resultado.Error)
            : RutasComunes.ErrorDeRegla(http, resultado.Error);
    }

    private static async Task<IResult> InvitarAsync(HttpContext http, IPermisosDelPortal permisos, InvitarAdministrador caso, CancellationToken cancelacion)
    {
        var sesion = http.SesionDePortal()!;
        if (!permisos.EnOrganizacion(sesion, PermisosDeCore.UsuarioAdministrar))
        {
            return RutasComunes.ErrorDeRegla(http, RutasDeEmpresasDelPortal.PermisoDenegado);
        }

        var peticion = await RutasComunes.LeerAsync<PeticionDeInvitacion>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.EjecutarAsync(peticion.Correo, sesion.OrganizacionId, sesion.UsuarioId, cancelacion);
        return resultado.EsCorrecto
            ? RutasComunes.Json(new { id = resultado.Valor.Id, codigo = resultado.Valor.Codigo, venceEn = resultado.Valor.VenceEn }, StatusCodes.Status201Created)
            : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> ListarInvitacionesAsync(HttpContext http, ListarInvitaciones caso, CancellationToken cancelacion)
    {
        if (!RutasComunes.TryLeerPagina(http, out var pagina))
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var estado = http.Request.Query.TryGetValue("estado", out var e) ? e.ToString() : null;
        return RutasComunes.Respuesta(http, await caso.EjecutarAsync(http.SesionDePortal()!, estado, pagina, cancelacion));
    }

    private static async Task<IResult> CancelarInvitacionAsync(HttpContext http, Guid id, CancelarInvitacion caso, CancellationToken cancelacion)
    {
        var resultado = await caso.EjecutarAsync(http.SesionDePortal()!, id, cancelacion);
        if (resultado.EsCorrecto)
        {
            return Results.NoContent();
        }

        return resultado.Error!.Codigo == ErroresDelPortal.InvitacionUsada
            ? RutasComunes.Error(http, StatusCodes.Status409Conflict, RutasComunes.TipoConflicto, resultado.Error)
            : RutasComunes.ErrorDeRegla(http, resultado.Error);
    }

    private static IResult Entrada(HttpContext http, Resultado<EntradaAlPortal> resultado, ErrorRegla rechazo)
    {
        if (!resultado.EsCorrecto)
        {
            http.Response.Cookies.Delete(Cookie, OpcionesDeCookie());
            return Error(http, StatusCodes.Status401Unauthorized, resultado.Error!);
        }

        var entrada = resultado.Valor;
        if (entrada.Espera is { } espera)
        {
            http.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(espera.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            return Error(http, StatusCodes.Status429TooManyRequests, ErroresDelPortal.Espera);
        }

        if (!entrada.Aceptada)
        {
            return Error(http, StatusCodes.Status401Unauthorized, rechazo);
        }

        http.Response.Cookies.Append(Cookie, entrada.Token!, OpcionesDeCookie());
        return RutasComunes.Json(new { marca = entrada.Marca, venceEn = entrada.VenceEn });
    }

    private static CookieOptions OpcionesDeCookie() => new() { Secure = true, HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/", IsEssential = true };

    private static IResult Error(HttpContext http, int estado, ErrorRegla error) => RutasComunes.Error(
        http, estado,
        estado switch
        {
            StatusCodes.Status401Unauthorized => RutasComunes.TipoAutenticacion,
            StatusCodes.Status403Forbidden => RutasComunes.TipoAcceso,
            StatusCodes.Status404NotFound => RutasComunes.TipoNoEncontrado,
            StatusCodes.Status429TooManyRequests => "demasiadas-peticiones",
            _ => RutasComunes.TipoRegla,
        },
        error);

    private static string Origen(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "desconocido";

    private static string? Navegador(HttpContext http) => http.Request.Headers.UserAgent.ToString() is { Length: > 0 } agente ? agente : null;
}
