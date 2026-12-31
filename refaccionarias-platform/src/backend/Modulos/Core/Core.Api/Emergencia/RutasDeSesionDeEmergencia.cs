using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Core.Aplicacion.Emergencia;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio.Portal;

namespace Plataforma.Core.Api.Emergencia;

internal sealed record PruebaDePosesionPeticion(string? Id, string? Desafio, string? Firma);

internal sealed record PeticionDeSesionDeEmergencia(PruebaDePosesionPeticion? Dispositivo, string? Usuario, string? Credencial);

/// <summary>
/// Sesión de emergencia en el central (SPEC-SYN-005 §5, §7 y §9; ADR-015 punto 6; ADR-016; IT-650): <c>POST /api/v1/syn/emergencia/sesion</c>
/// <c>{ dispositivo: { id, desafio, firma }, usuario, credencial }</c> → 200 <c>{ token, venceEn }</c>. Sin sesión: la protegen la firma del desafío, la credencial
/// central y los límites del portal. Todo rechazo es el mismo 401 <c>syn.emergencia.acceso_no_valido</c> (D2): no dice si faltó la emergencia, la PC, la firma,
/// el usuario, la credencial o el permiso. En espera por intentos, 429 <c>portal.acceso.espera</c> con <c>Retry-After</c>. Sin caché y con cuerpo de 4 KB como
/// máximo. El origen de los límites es la conexión (el anfitrión central ya lo tomó del proxy de confianza, si lo hay), nunca el cuerpo. La firma se pide al
/// abrir; cada uso del token lo revisa <see cref="LeerSesionDeEmergencia"/> (D1). Solo la mapea el anfitrión central, bajo el grupo de SYN.
/// </summary>
public static class RutasDeSesionDeEmergencia
{
    /// <summary>El único código de rechazo de la sesión de emergencia (IT-650 D2).</summary>
    public const string CodigoAccesoNoValido = "syn.emergencia.acceso_no_valido";

    private const int LimiteDeCuerpo = 4 * 1024;

    private static readonly ErrorRegla AccesoNoValido = new(CodigoAccesoNoValido, "Acceso de emergencia no válido.");

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        // IT-962 (regla 11): sin .Idempotente() a propósito; el desafío es de un solo uso: la repetición responde 401 y no crea otra sesión (IdempotenciaDelEnlaceYEmergenciaPruebas).
        grupo.MapPost("/sesion", AbrirAsync).WithMetadata(new RequestSizeLimitAttribute(LimiteDeCuerpo));
    }

    private static async Task<IResult> AbrirAsync(HttpContext http, AbrirSesionDeEmergencia caso, CancellationToken cancelacion)
    {
        http.Response.Headers.CacheControl = "no-store";
        var peticion = await RutasComunes.LeerAsync<PeticionDeSesionDeEmergencia>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        // Sin «dispositivo» el intento cuenta y se rechaza igual que una firma mala.
        var d = peticion.Dispositivo;
        var comando = new ComandoDeSesionDeEmergencia(
            new PruebaDePosesion(d?.Id, d?.Desafio, d?.Firma), peticion.Usuario, peticion.Credencial, Origen(http), Navegador(http));
        var resultado = await caso.EjecutarAsync(comando, cancelacion);
        if (!resultado.EsCorrecto)
        {
            return RutasComunes.Error(http, StatusCodes.Status401Unauthorized, RutasComunes.TipoAutenticacion, AccesoNoValido);
        }

        var abierta = resultado.Valor;
        if (abierta.Espera is { } espera)
        {
            http.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(espera.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            return RutasComunes.Error(http, StatusCodes.Status429TooManyRequests, "limite-excedido", ErroresDelPortal.Espera);
        }

        return abierta.Aceptada
            ? RutasComunes.Json(new { token = abierta.Token, venceEn = abierta.VenceEn })
            : RutasComunes.Error(http, StatusCodes.Status401Unauthorized, RutasComunes.TipoAutenticacion, AccesoNoValido);
    }

    private static string Origen(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "desconocido";

    private static string? Navegador(HttpContext http) => http.Request.Headers.UserAgent.ToString() is { Length: > 0 } agente ? agente : null;
}
