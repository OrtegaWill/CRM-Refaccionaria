using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Api;

internal sealed record PeticionDeDesafioDeEmergencia(string? DispositivoId);

/// <summary>
/// Desafío de la sesión de emergencia en el central (SPEC-SYN-005 §5 y §7; ADR-016; IT-650): <c>POST /api/v1/syn/emergencia/sesion/desafio</c>
/// <c>{ dispositivoId }</c>, sin sesión, con las mismas respuestas que <c>POST /syn/desafios</c>: 200 <c>{ desafio, venceEn }</c>; 403
/// <c>core.sesion.dispositivo_no_autorizado</c> con <c>motivo</c> <c>no-reconocida</c> para una PC desconocida, no activa o sin emergencia abierta (la misma respuesta); 429
/// <c>syn.desafio.demasiados_intentos</c>. Solo lo mapea el anfitrión central: <see cref="SincronizacionModulo"/> no la declara en la sucursal. El origen de
/// los límites es la conexión (o el proxy de confianza del anfitrión), nunca el cuerpo.
/// </summary>
public static class RutasDeEmergenciaCentral
{
    public const string RutaBase = "/api/v1/syn/emergencia";
    private const int LimiteDeCuerpo = 4 * 1024;

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        // IT-962 (regla 11): sin .Idempotente() a propósito; el desafío no crea documento (solo un desafío efímero de un solo uso, 20 vivos por PC y con espera por origen); la sesión que lo consume está en Core y se prueba en IdempotenciaDelEnlaceYEmergenciaPruebas.
        grupo.MapPost("/sesion/desafio", DesafiarAsync).WithMetadata(new RequestSizeLimitAttribute(LimiteDeCuerpo));
    }

    private static async Task<IResult> DesafiarAsync(HttpContext http, EmitirDesafioDeEmergencia caso, CancellationToken cancelacion)
    {
        http.Response.Headers.CacheControl = "no-store";
        var peticion = await RutasComunes.LeerAsync<PeticionDeDesafioDeEmergencia>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        // Un identificador que no es un GUID se trata como una PC desconocida: el mismo 403.
        var resultado = Guid.TryParse(peticion.DispositivoId, out var id)
            ? await caso.EjecutarAsync(id, OrigenDe(http), cancelacion)
            : Resultado.Correcto(new ResultadoDeDesafio(null, MotivosDeDispositivo.NoReconocida));
        var desafio = resultado.Valor;
        if (desafio.Limitado)
        {
            return RutasComunes.Error(http, StatusCodes.Status429TooManyRequests, RutasComunes.TipoLimite, ErroresSincronizacion.DemasiadosDesafios());
        }

        // Siempre «no-reconocida»: la PC no sabe si le falta la emergencia, si el central no la conoce o si está fuera (la misma respuesta).
        return desafio.Desafio is { } emitido
            ? RutasComunes.Json(emitido)
            : RutasComunes.Error(http, StatusCodes.Status403Forbidden, RutasComunes.TipoAcceso, ErroresDeCanal.DispositivoNoAutorizado(), MotivosDeDispositivo.NoReconocida);
    }

    private static string OrigenDe(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "desconocido";
}
