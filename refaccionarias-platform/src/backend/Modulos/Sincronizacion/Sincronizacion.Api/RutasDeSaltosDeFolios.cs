using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Api;

internal sealed record PeticionDeFirmaDeSalto(string? Motivo, Guid? AutorizacionId);

/// <summary>
/// Saltos de folios de una restauración, solo en el servidor de la sucursal (SPEC-SYN-002 §8.9, DEC-346 y DEC-348; IT-1324): no hay ruta en el portal ni orden del
/// central. Permiso <c>syn.salto_folios.solicitar</c>; la firma la da otra persona con <c>syn.salto_folios.firmar</c> en el diálogo de autorización. La empresa y la
/// sucursal salen de la sesión. No existe en la sucursal: 404 <c>core.no_existe</c>; no está pendiente: 409 <c>syn.salto_folios.transicion_invalida</c>.
/// </summary>
internal static class RutasDeSaltosDeFolios
{
    private const string Permiso = PermisosDeSincronizacion.SaltoDeFoliosSolicitar;

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet("/saltos-de-folios", ListarAsync).ConPermiso(Permiso);
        grupo.MapPost("/saltos-de-folios/{id:guid}/firma", FirmarAsync).ConPermiso(Permiso).Idempotente()
            .WithMetadata(new RequestSizeLimitAttribute(RutasComunes.LimiteDeCuerpo));
    }

    private static async Task<IResult> ListarAsync(IContextoOperacion contexto, SaltosDeFolios caso, CancellationToken cancelacion) =>
        RutasComunes.Json(await caso.ListarAsync(contexto.SesionRequerida, cancelacion));

    private static async Task<IResult> FirmarAsync(Guid id, HttpContext http, IContextoOperacion contexto, SaltosDeFolios caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeFirmaDeSalto>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.FirmarAsync(contexto.SesionRequerida, id, peticion.Motivo, peticion.AutorizacionId, cancelacion);
        return resultado switch
        {
            { EsCorrecto: true } => RutasComunes.Json(resultado.Valor),
            { Error.Codigo: ErroresSincronizacion.CodigoTransicionDeSaltoDeFolios } =>
                RutasComunes.Error(http, StatusCodes.Status409Conflict, RutasComunes.TipoConflicto, resultado.Error),
            _ => RutasComunes.ErrorDeRegla(http, resultado.Error!),
        };
    }
}
