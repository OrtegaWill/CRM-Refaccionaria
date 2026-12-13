using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Taller.Aplicacion;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Api;

/// <summary>Lo previo a entregar (estado y saldo del documento, garantías propuestas), pasar a crédito y entregar la unidad (SPEC-TAL-004 §5.1 y §6.1 puntos 7 y 8; IT-553, OC-19a). Leen, llaman al caso de uso y responden; sin reglas. Las escrituras son idempotentes.</summary>
internal static class RutasDeEntrega
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet("/ordenes/{id:guid}/entrega", PrevioAsync).ConPermiso(PermisosDeTaller.OrdenConsultar);
        grupo.MapPost("/ordenes/{id:guid}/pasar-a-credito", PasarACreditoAsync).ConPermiso(PermisosDeTaller.OrdenEntregar).Idempotente();
        grupo.MapPost("/ordenes/{id:guid}/entregar", EntregarAsync).ConPermiso(PermisosDeTaller.OrdenEntregar).Idempotente();
    }

    private static async Task<IResult> PrevioAsync(Guid id, HttpContext http, EntregaDeUnidad caso, CancellationToken ct) =>
        await caso.PrevioAsync(id, ct) is { } r ? RespuestasApi.Json(r) : RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La orden"));

    private static async Task<IResult> PasarACreditoAsync(Guid id, HttpContext http, IConexionOperacion operacion, EntregaDeUnidad caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PasarACreditoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.orden.pasar_a_credito", c => caso.PasarACreditoAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> EntregarAsync(Guid id, HttpContext http, IConexionOperacion operacion, EntregaDeUnidad caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<EntregarPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.orden.entregar", c => caso.EntregarAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }
}
