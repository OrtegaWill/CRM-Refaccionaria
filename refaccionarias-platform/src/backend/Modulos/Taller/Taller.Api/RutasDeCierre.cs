using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Aplicacion;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Api;

/// <summary>
/// Condiciones de cierre, cierre técnico (también el nuevo cierre, fila 17) y cobro complementario (SPEC-TAL-004 §5.1 y §6.1 puntos 5 y 6; IT-538 e IT-539, OC-18). Leen, llaman al caso de uso y
/// responden; sin reglas. Las escrituras son idempotentes.
/// </summary>
internal static class RutasDeCierre
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limiteListas = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 4);
        var limiteConsumos = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 16); // IT-1171: sin máximo de líneas, cada una con su motivo.
        grupo.MapGet("/ordenes/{id:guid}/condiciones-cierre", CondicionesAsync).ConPermiso(PermisosDeTaller.OrdenConsultar);
        grupo.MapPost("/ordenes/{id:guid}/cerrar", CerrarAsync).ConPermiso(PermisosDeTaller.OrdenCerrar).SuspendibleEnEmergencia().Idempotente().WithMetadata(limiteConsumos);
        grupo.MapPost("/ordenes/{id:guid}/cobro-complementario", ComplementarioAsync).ConPermiso(PermisosDeTaller.OrdenCerrar).SuspendibleEnEmergencia().Idempotente().WithMetadata(limiteListas); // IT-539; IT-610: crea documento
    }

    private static async Task<IResult> CondicionesAsync(Guid id, HttpContext http, CierreTecnico caso, CancellationToken ct)
    {
        var r = await caso.CondicionesAsync(id, ct);
        if (r is null)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La orden"));
        }

        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> CerrarAsync(Guid id, HttpContext http, IConexionOperacion operacion, CierreTecnico caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CerrarOrdenPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.orden.cerrar", c => caso.CerrarAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> ComplementarioAsync(Guid id, HttpContext http, IConexionOperacion operacion, CierreTecnico caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CobroComplementarioPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.orden.cobro_complementario", c => caso.CobroComplementarioAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }
}
