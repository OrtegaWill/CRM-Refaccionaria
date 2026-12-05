using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Aplicacion;
using Plataforma.Finanzas.Contratos;

namespace Plataforma.Finanzas.Api;

/// <summary>Línea de crédito (SPEC-FIN-001 §5.1): una por cliente para toda la empresa. No hay <c>DELETE</c>: se cancela con <c>estado</c> y motivo.</summary>
internal static class RutasDeCreditos
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        grupo.MapGet("/creditos/{terceroId:guid}", async (Guid terceroId, HttpContext http, IContextoOperacion c, AdministrarLineasDeCredito caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, terceroId, ct))).ConPermiso(PermisosDeFinanzas.CreditoAdministrar).LecturaHistorica();
        grupo.MapPut("/creditos/{terceroId:guid}", GuardarAsync).ConPermiso(PermisosDeFinanzas.CreditoAdministrar).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> GuardarAsync(Guid terceroId, HttpContext http, IContextoOperacion c, AdministrarLineasDeCredito caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeLinea>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.GuardarAsync(c.SesionRequerida, terceroId, peticion, ct);
        if (!r.EsCorrecto)
        {
            return RespuestasApi.ErrorDeRegla(http, r.Error!);
        }

        return r.Valor.Creada ? RespuestasApi.Creado($"/api/v1/fin/creditos/{terceroId}", r.Valor.Linea) : RespuestasApi.Json(r.Valor.Linea);
    }
}
