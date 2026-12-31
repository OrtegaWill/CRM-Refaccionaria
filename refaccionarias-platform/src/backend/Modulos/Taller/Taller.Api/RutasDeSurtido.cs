using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Taller.Aplicacion;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Api;

/// <summary>
/// Refacciones de la orden: solicitar surtido, pendientes de surtir, entregar al técnico, devolver y ajustar lo requerido (SPEC-TAL-003 §6.1 punto 4; IT-523, OC-12); sustituir y completar reservas (IT-528, OC-14) y las líneas sin importes (IT-557). Leen, llaman al caso de uso
/// y responden; sin reglas. Toda escritura es idempotente.
/// </summary>
internal static class RutasDeSurtido
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        var limiteListas = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 4);
        grupo.MapPost("/ordenes/{id:guid}/solicitudes-surtido", SolicitarAsync).ConPermiso(PermisosDeTaller.RefaccionSolicitar).Idempotente().WithMetadata(limiteListas);
        grupo.MapGet("/ordenes/{id:guid}/lineas", LineasAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapGet("/surtido-pendiente", PendientesAsync).ConPermiso(PermisosDeTaller.RefaccionEntregar);
        grupo.MapGet("/ordenes/{id:guid}/lineas/{lineaId:guid}/entregas", ListarAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapPost("/ordenes/{id:guid}/lineas/{lineaId:guid}/entregas", EntregarAsync).ConPermiso(PermisosDeTaller.RefaccionEntregar).Idempotente().WithMetadata(limiteListas);
        grupo.MapPost("/ordenes/{id:guid}/lineas/{lineaId:guid}/devoluciones", DevolverAsync).ConPermiso(PermisosDeTaller.RefaccionDevolver).Idempotente().WithMetadata(limiteListas);
        grupo.MapPost("/ordenes/{id:guid}/lineas/{lineaId:guid}/ajustar-requerido", AjustarAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/ordenes/{id:guid}/lineas/{lineaId:guid}/sustituir", SustituirAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente().WithMetadata(limiteListas);
        grupo.MapPost("/ordenes/{id:guid}/completar-reservas", CompletarAsync).ConPermiso(PermisosDeTaller.RefaccionSolicitar).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> SolicitarAsync(Guid id, HttpContext http, IConexionOperacion operacion, SurtirRefacciones caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<SolicitarSurtidoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.surtido.solicitar", c => caso.SolicitarAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> PendientesAsync(HttpContext http, SurtirRefacciones caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "ordenId", out var ordenId)
            || !ParametrosDeConsulta.TryGuid(http, "almacenId", out var almacenId) || !ParametrosDeConsulta.TryBooleano(http, "solicitadas", out var solicitadas))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Json(await caso.PendientesAsync(ParametrosDeConsulta.Texto(http, "q"), ordenId, solicitadas, almacenId, pagina, ct));
    }

    private static async Task<IResult> LineasAsync(Guid id, HttpContext http, SurtirRefacciones caso, CancellationToken ct)
    {
        var lineas = await caso.ListarLineasAsync(id, ct);
        return lineas is null ? RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La orden")) : RespuestasApi.Json(new { elementos = lineas });
    }

    private static async Task<IResult> ListarAsync(Guid id, Guid lineaId, HttpContext http, SurtirRefacciones caso, CancellationToken ct)
    {
        var lista = await caso.ListarEntregasAsync(id, lineaId, ct);
        return lista is null ? RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La línea")) : RespuestasApi.Json(new { elementos = lista });
    }

    private static async Task<IResult> EntregarAsync(Guid id, Guid lineaId, HttpContext http, IConexionOperacion operacion, SurtirRefacciones caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<EntregarRefaccionPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.refaccion.entregar", c => caso.EntregarAsync(id, lineaId, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/ordenes/{id}/lineas/{lineaId}/entregas/{r.Valor.EntregaId}", r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> DevolverAsync(Guid id, Guid lineaId, HttpContext http, IConexionOperacion operacion, SurtirRefacciones caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<DevolverRefaccionPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.refaccion.devolver", c => caso.DevolverAsync(id, lineaId, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/ordenes/{id}/lineas/{lineaId}/entregas/{r.Valor.EntregaId}", r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> AjustarAsync(Guid id, Guid lineaId, HttpContext http, IConexionOperacion operacion, SurtirRefacciones caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<AjustarRequeridoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.refaccion.ajustar_requerido", c => caso.AjustarAsync(id, lineaId, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> SustituirAsync(Guid id, Guid lineaId, HttpContext http, IConexionOperacion operacion, SustituirLinea caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<SustituirLineaPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.linea.sustituir", c => caso.SustituirAsync(id, lineaId, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/ordenes/{id}/lineas/{r.Valor.LineaNueva.Id}", r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> CompletarAsync(Guid id, HttpContext http, IConexionOperacion operacion, CompletarReservas caso, CancellationToken ct)
    {
        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.reservas.completar", c => caso.CompletarAsync(id, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }
}
