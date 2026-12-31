using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Api;

internal sealed record ClavePublicaPeticion(string? Kty, string? Crv, string? X, string? Y);

internal sealed record DescripcionPeticion(string? Nombre, string? Navegador, string? Sistema);

internal sealed record PeticionDeActivacion(string? Codigo, ClavePublicaPeticion? ClavePublica, DescripcionPeticion? Descripcion);

/// <summary>El cuerpo de <c>POST /syn/activacion/equipo</c>. No tiene campo de huella: si llega uno, se ignora.</summary>
internal sealed record DescripcionDeEquipoPeticion(string? Nombre, string? Sistema);

internal sealed record PeticionDeActivacionDeEquipo(string? Codigo, DescripcionDeEquipoPeticion? Descripcion, string? Proteccion);

/// <summary>El cuerpo de <c>POST /syn/activacion/movil</c>. No tiene campo de huella: si llega uno, se ignora.</summary>
internal sealed record PeticionDeActivacionDeMovil(string? Codigo, string? Plataforma);

internal sealed record PeticionDeDesafio(string? DispositivoId);

/// <summary>
/// Activación, desafío y estado (SPEC-SYN-001 §5). Activación y desafío van <c>.SinSesion()</c>: la PC todavía no tiene sesión.
/// El estado exige sesión válida y ningún permiso concreto: cualquier usuario lo ve en la barra superior.
/// </summary>
internal static class RutasDeActivacion
{
    private const int LimiteDeCuerpo = 4 * 1024;

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(LimiteDeCuerpo);
        grupo.MapPost("/activacion", ActivarAsync).SinSesion().WithMetadata(limite);
        grupo.MapPost("/activacion/equipo", ActivarEquipoAsync).SinSesion().WithMetadata(limite);
        grupo.MapPost("/activacion/movil", ActivarMovilAsync).SinSesion().WithMetadata(limite);
        grupo.MapGet("/activacion/movil/{ficha}", DescargarMovil).SinSesion();
        grupo.MapGet("/equipo", ConsultarEquipoAsync).SinSesion();
        grupo.MapPost("/desafios", DesafiarAsync).SinSesion().WithMetadata(limite);
        grupo.MapGet("/estado", Estado).ConSesion();
    }

    private static async Task<IResult> ActivarAsync(HttpContext http, ActivarDispositivo caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeActivacion>(http, cancelacion);
        if (peticion?.ClavePublica is not { } clave)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var descripcion = peticion.Descripcion ?? new DescripcionPeticion(null, null, null);
        var resultado = await caso.EjecutarAsync(
            new ComandoDeActivacion(
                peticion.Codigo, clave.Kty, clave.Crv, clave.X, clave.Y, new DescripcionDePc(descripcion.Nombre, descripcion.Navegador, descripcion.Sistema), OrigenDe(http)),
            cancelacion);
        http.Response.Headers.CacheControl = "no-store";
        if (!resultado.EsCorrecto)
        {
            return RutasComunes.ErrorDeRegla(http, resultado.Error!);
        }

        return resultado.Valor.Activacion is { } activacion
            ? RutasComunes.Json(activacion, StatusCodes.Status201Created)
            : RutasComunes.Error(http, StatusCodes.Status422UnprocessableEntity, RutasComunes.TipoRegla, ErroresSincronizacion.ActivacionNoValida());
    }

    /// <summary>La huella sale solo de la conexión TLS (ADR-018, decisión 4): nunca del cuerpo ni de un encabezado.</summary>
    private static async Task<IResult> ActivarEquipoAsync(HttpContext http, ActivarEquipo caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeActivacionDeEquipo>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.EjecutarAsync(
            new ComandoDeActivacionDeEquipo(
                HuellaDeConexion.DeCertificado(http.Connection.ClientCertificate), peticion.Codigo, peticion.Descripcion?.Nombre, peticion.Descripcion?.Sistema, peticion.Proteccion, OrigenDe(http)),
            cancelacion);
        http.Response.Headers.CacheControl = "no-store";
        if (!resultado.EsCorrecto)
        {
            return RutasComunes.ErrorDeRegla(http, resultado.Error!);
        }

        return resultado.Valor.Activacion is { } activacion
            ? RutasComunes.Json(activacion, StatusCodes.Status201Created)
            : RutasComunes.Error(http, StatusCodes.Status422UnprocessableEntity, RutasComunes.TipoRegla, ErroresSincronizacion.ActivacionNoValida());
    }

    /// <summary>La única respuesta que lleva la contraseña del archivo; <c>descarga</c> es la ruta de su única descarga.</summary>
    private static async Task<IResult> ActivarMovilAsync(HttpContext http, ActivarMovil caso, CancellationToken cancelacion)
    {
        http.Response.Headers.CacheControl = "no-store";
        var peticion = await RutasComunes.LeerAsync<PeticionDeActivacionDeMovil>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.EjecutarAsync(new ComandoDeActivacionDeMovil(peticion.Codigo, peticion.Plataforma, OrigenDe(http)), cancelacion);
        if (!resultado.EsCorrecto)
        {
            return RutasComunes.ErrorDeRegla(http, resultado.Error!);
        }

        return resultado.Valor.Movil is { } movil
            ? RutasComunes.Json(
                new { dispositivoId = movil.DispositivoId, contrasena = movil.Contrasena, descarga = $"{http.Request.PathBase}{http.Request.Path.Value!.TrimEnd('/')}/{movil.Ficha}" },
                StatusCodes.Status201Created)
            : RutasComunes.Error(http, StatusCodes.Status422UnprocessableEntity, RutasComunes.TipoRegla, ErroresSincronizacion.ActivacionNoValida());
    }

    /// <summary>Entrega el archivo una sola vez. Ficha desconocida, usada o vencida: el mismo 404.</summary>
    private static IResult DescargarMovil(HttpContext http, string ficha, IEntregaUnica entrega)
    {
        http.Response.Headers.CacheControl = "no-store";
        return entrega.Retirar(ficha) is { } archivo
            ? Results.File(archivo.Bytes, archivo.TipoDeContenido, archivo.Nombre)
            : RutasComunes.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Descarga"));
    }

    private static async Task<IResult> ConsultarEquipoAsync(HttpContext http, ConsultarEquipo caso, CancellationToken cancelacion)
    {
        var equipo = await caso.EjecutarAsync(HuellaDeConexion.DeCertificado(http.Connection.ClientCertificate), cancelacion);
        http.Response.Headers.CacheControl = "no-store";
        return RutasComunes.Json(
            equipo.Autorizado
                ? new { autorizado = true, dispositivoId = equipo.DispositivoId, nombre = equipo.Nombre, tipo = equipo.Tipo, sucursal = equipo.Sucursal }
                : (object)new { autorizado = false, motivo = equipo.Motivo });
    }

    private static async Task<IResult> DesafiarAsync(HttpContext http, EmitirDesafio caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeDesafio>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        // Un identificador que no es un GUID se trata como una PC desconocida: el mismo 403, sin motivo.
        var resultado = Guid.TryParse(peticion.DispositivoId, out var id)
            ? await caso.EjecutarAsync(id, OrigenDe(http), cancelacion)
            : Plataforma.Compartido.Resultado.Correcto(new ResultadoDeDesafio(null, null));
        http.Response.Headers.CacheControl = "no-store";
        var desafio = resultado.Valor;
        if (desafio.Limitado)
        {
            // 429 y no 403: la aplicación trata el 403 como PC no autorizada y cerraría la sesión.
            return RutasComunes.Error(http, StatusCodes.Status429TooManyRequests, RutasComunes.TipoLimite, ErroresSincronizacion.DemasiadosDesafios());
        }

        return desafio.Desafio is { } emitido
            ? RutasComunes.Json(emitido)
            : RutasComunes.Error(http, StatusCodes.Status403Forbidden, RutasComunes.TipoAcceso, ErroresDeCanal.DispositivoNoAutorizado(), desafio.Motivo);
    }

    private static string OrigenDe(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "desconocido";

    private static async Task<IResult> Estado(ConsultarEstadoDelEnlace caso, CancellationToken cancelacion) => RutasComunes.Json(await caso.EjecutarAsync(cancelacion));
}
