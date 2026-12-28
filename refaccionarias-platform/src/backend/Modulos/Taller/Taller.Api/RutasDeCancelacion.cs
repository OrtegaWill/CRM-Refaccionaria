using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Taller.Aplicacion;
using Plataforma.Taller.Contratos;

namespace Plataforma.Taller.Api;

/// <summary>
/// Cancelar la orden y clasificar lo que no regresa (SPEC-TAL-001 §6 «Cancelar»; SPEC-TAL-004 §6.1 punto 9; IT-531, OC-16). Leen, llaman al caso de uso y responden; sin reglas.
/// Las dos son escrituras idempotentes con el permiso <c>tal.orden.cancelar</c>.
/// </summary>
internal static class RutasDeCancelacion
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        var limiteListas = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 16); // IT-1171: sin máximo de líneas, cada consumo con su motivo.
        grupo.MapPost("/ordenes/{id:guid}/cancelar", CancelarAsync).ConPermiso(PermisosDeTaller.OrdenCancelar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/ordenes/{id:guid}/clasificar-consumo", ClasificarAsync).ConPermiso(PermisosDeTaller.OrdenCancelar).Idempotente().WithMetadata(limiteListas);
    }

    private static async Task<IResult> CancelarAsync(Guid id, HttpContext http, IConexionOperacion operacion, CancelarOrden caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CancelarOrdenPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.orden.cancelar", c => caso.CancelarAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> ClasificarAsync(Guid id, HttpContext http, IConexionOperacion operacion, CancelarOrden caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<ClasificarConsumoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.orden.clasificar_consumo", c => caso.ClasificarAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }
}
