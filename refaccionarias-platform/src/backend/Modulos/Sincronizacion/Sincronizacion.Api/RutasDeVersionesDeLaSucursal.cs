using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Contratos;

namespace Plataforma.Sincronizacion.Api;

internal sealed record PeticionDeRechazoDeVersion(string? Motivo);

/// <summary>
/// Versiones en espera de confirmación en la sucursal (enmienda de la política de precios E7, DEC-284 N3, DEC-286; IT-704). Permiso local
/// <c>syn.version.confirmar</c>; la empresa y la sucursal salen de la sesión. Ya no en espera: 409 <c>syn.version.transicion_invalida</c>; no existe en
/// la sucursal: 404 <c>core.no_existe</c>.
/// </summary>
internal static class RutasDeVersionesDeLaSucursal
{
    private const string Permiso = PermisosDeSincronizacion.VersionConfirmar;

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RutasComunes.LimiteDeCuerpo);
        grupo.MapGet("/versiones/en-espera", ConsultarAsync).ConPermiso(Permiso);
        grupo.MapPost("/versiones/{ambito}/{numero:long}/confirmar", ConfirmarAsync).ConPermiso(Permiso).Idempotente().WithMetadata(limite);
        grupo.MapPost("/versiones/{ambito}/{numero:long}/rechazar", RechazarAsync).ConPermiso(Permiso).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> ConsultarAsync(IContextoOperacion contexto, VersionesEnEspera caso, CancellationToken cancelacion) =>
        RutasComunes.Json(await caso.ConsultarAsync(contexto.SesionRequerida, cancelacion));

    private static async Task<IResult> ConfirmarAsync(
        string ambito, long numero, HttpContext http, IContextoOperacion contexto, VersionesEnEspera caso, CancellationToken cancelacion) =>
        Responder(http, await caso.ConfirmarAsync(contexto.SesionRequerida, ambito, numero, cancelacion));

    private static async Task<IResult> RechazarAsync(
        string ambito, long numero, HttpContext http, IContextoOperacion contexto, VersionesEnEspera caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeRechazoDeVersion>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        return Responder(http, await caso.RechazarAsync(contexto.SesionRequerida, ambito, numero, peticion.Motivo, cancelacion));
    }

    private static IResult Responder(HttpContext http, Resultado<VersionResueltaDto> resultado) => resultado switch
    {
        { EsCorrecto: true } => RutasComunes.Json(resultado.Valor),
        { Error.Codigo: VersionesEnEspera.CodigoTransicionInvalida } => RutasComunes.Error(http, StatusCodes.Status409Conflict, RutasComunes.TipoConflicto, resultado.Error),
        _ => RutasComunes.ErrorDeRegla(http, resultado.Error!),
    };
}
