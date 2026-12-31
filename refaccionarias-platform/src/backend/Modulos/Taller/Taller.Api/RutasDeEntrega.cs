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

/// <summary>Lo previo a entregar (estado y saldo del documento, garantías propuestas), pasar a crédito y entregar la unidad (SPEC-TAL-004 §5.1 y §6.1 puntos 7 y 8; IT-553, OC-19a); comprobante, garantías y reingresos (puntos 8 a 10; IT-554, OC-19b). Leen, llaman al caso de uso y responden; sin reglas. Las escrituras son idempotentes.</summary>
internal static class RutasDeEntrega
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        var limiteListas = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 4);
        var limiteGarantias = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 16); // IT-1171: sin máximo de líneas, cada garantía con hasta 1000 de condiciones.
        grupo.MapGet("/ordenes/{id:guid}/entrega", PrevioAsync).ConPermiso(PermisosDeTaller.OrdenConsultar);
        grupo.MapPost("/ordenes/{id:guid}/pasar-a-credito", PasarACreditoAsync).ConPermiso(PermisosDeTaller.OrdenEntregar).SuspendibleEnEmergencia().Idempotente().WithMetadata(limite);
        grupo.MapPost("/ordenes/{id:guid}/entregar", EntregarAsync).ConPermiso(PermisosDeTaller.OrdenEntregar).Idempotente().WithMetadata(limiteGarantias);

        // OC-19b (IT-554): comprobante de entrega, garantías y reingreso de piezas después del cierre.
        grupo.MapGet("/ordenes/{id:guid}/entrega/pdf", ComprobanteAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapGet("/garantias", GarantiasAsync).ConPermiso(PermisosDeTaller.OrdenConsultarTodas);
        grupo.MapPost("/ordenes/{id:guid}/reingresos", ReingresarAsync).ConPermiso(PermisosDeTaller.RefaccionDevolver).Idempotente().WithMetadata(limiteListas);
    }

    private static async Task<IResult> ComprobanteAsync(Guid id, HttpContext http, ComprobanteDeEntrega caso, CancellationToken ct)
    {
        var r = await caso.GenerarAsync(id, ct);
        if (!r.EsCorrecto)
        {
            return RutasDeOrdenes.Falla(http, r.Error!);
        }

        http.Response.Headers.ContentDisposition = $"inline; filename=\"{r.Valor.NombreDeArchivo}\"";
        return Results.Bytes(r.Valor.Contenido, "application/pdf");
    }

    private static async Task<IResult> GarantiasAsync(HttpContext http, ConsultarGarantias caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "unidadId", out var unidadId)
            || !ParametrosDeConsulta.TryGuid(http, "clienteId", out var clienteId) || !ParametrosDeConsulta.TryBooleano(http, "activas", out var activas))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Json(await caso.ListarAsync(unidadId, clienteId, activas, pagina, ct));
    }

    private static async Task<IResult> ReingresarAsync(Guid id, HttpContext http, IConexionOperacion operacion, SurtirRefacciones caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<ReingresarPiezaPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.refaccion.reingresar", c => caso.ReingresarAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/ordenes/{id}/reingresos/{r.Valor.ReingresoId}", r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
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
