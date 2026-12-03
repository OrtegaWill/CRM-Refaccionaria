using Microsoft.AspNetCore.Http;
using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;

namespace Plataforma.Caja.Api;

/// <summary>Traduce los errores de POS a su respuesta. Lo que <see cref="RespuestasApi.ErrorDeRegla"/> no cubre: el turno que no existe para el usuario (404) y el identificador de la terminal repetido (409).</summary>
internal static class RespuestasCaja
{
    public static IResult Error(HttpContext http, ErrorRegla error) =>
        error.Codigo switch
        {
            ErroresCaja.CodigoTurnoNoAbierto => RespuestasApi.Error(http, StatusCodes.Status404NotFound, RespuestasApi.TipoNoEncontrado, error),
            var c when c.EndsWith(".ya_registrado", StringComparison.Ordinal) || c.EndsWith(".ya_registrada", StringComparison.Ordinal) => RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, error),
            _ => RespuestasApi.ErrorDeRegla(http, error),
        };

    public static IResult Respuesta<T>(HttpContext http, Resultado<T> resultado, int estado = StatusCodes.Status200OK)
        where T : notnull =>
        resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor, estado) : Error(http, resultado.Error!);

    public static IResult Creado<T>(HttpContext http, Resultado<T> resultado, string ubicacion)
        where T : notnull =>
        resultado.EsCorrecto ? RespuestasApi.Creado(ubicacion, resultado.Valor) : Error(http, resultado.Error!);
}
