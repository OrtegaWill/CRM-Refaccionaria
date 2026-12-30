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
/// Actividades, tramos, incidencias, terminar el trabajo y cancelar una línea de mano de obra (SPEC-TAL-003 §6.1 puntos 4 y 8; IT-530, OC-15). Leen, llaman al caso de uso y responden; sin reglas.
/// Toda escritura es idempotente.
/// </summary>
internal static class RutasDeActividades
{
    private const string Actividad = "/ordenes/{id:guid}/actividades/{actId:guid}";

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        var limiteListas = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 4);
        grupo.MapGet("/ordenes/{id:guid}/actividades", ListarAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapGet("/mis-actividades", MiasAsync).ConPermiso(PermisosDeTaller.ActividadRegistrar);
        grupo.MapPost("/ordenes/{id:guid}/actividades", CrearAsync).ConPermiso(PermisosDeTaller.ActividadRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPost($"{Actividad}/iniciar", IniciarAsync).ConPermiso(PermisosDeTaller.ActividadRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPost($"{Actividad}/pausar", PausarAsync).ConPermiso(PermisosDeTaller.ActividadRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPost($"{Actividad}/terminar", TerminarAsync).ConPermiso(PermisosDeTaller.ActividadRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPost($"{Actividad}/cancelar", CancelarAsync).ConPermiso(PermisosDeTaller.ActividadRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPost($"{Actividad}/tramos/{{tramoId:guid}}/corregir", CorregirAsync).ConPermiso(PermisosDeTaller.AsignacionAdministrar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/ordenes/{id:guid}/incidencias", IncidenciaAsync).ConPermiso(PermisosDeTaller.ActividadRegistrar).Idempotente().WithMetadata(limiteListas);
        grupo.MapPost("/ordenes/{id:guid}/terminar-trabajo", TerminarTrabajoAsync).ConPermiso(PermisosDeTaller.ActividadRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/ordenes/{id:guid}/lineas/{lineaId:guid}/cancelar", CancelarLineaAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> ListarAsync(Guid id, HttpContext http, RegistrarActividades caso, CancellationToken ct)
    {
        var lista = await caso.ListarAsync(id, ct);
        return lista is null ? RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La orden")) : RespuestasApi.Json(new { elementos = lista });
    }

    private static async Task<IResult> MiasAsync(HttpContext http, RegistrarActividades caso, CancellationToken ct)
    {
        var estado = ParametrosDeConsulta.Texto(http, "estado");
        string? guardado = estado switch
        {
            null => null,
            "enCurso" => Actividades.EnCurso,
            "pendiente" or "pausada" or "terminada" or "cancelada" => estado,
            _ => string.Empty,
        };
        if (guardado == string.Empty)
        {
            // El estado viaja en camelCase, como en las respuestas: «en_curso» (el de la base) no es un valor del contrato.
            return RespuestasApi.ErrorDeRegla(http, ErroresTaller.DatoInvalido("estado", "Debe ser pendiente, enCurso, pausada, terminada o cancelada."));
        }

        if (!RespuestasApi.TryLeerPagina(http, out var pagina))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Json(await caso.MiasAsync(guardado, pagina, ct));
    }

    private static async Task<IResult> CrearAsync(Guid id, HttpContext http, IConexionOperacion operacion, RegistrarActividades caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CrearActividadPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.actividad.crear", c => caso.CrearAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/ordenes/{id}/actividades/{r.Valor.Actividad.Id}", r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> IniciarAsync(Guid id, Guid actId, HttpContext http, IConexionOperacion operacion, RegistrarActividades caso, CancellationToken ct)
    {
        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.actividad.iniciar", c => caso.IniciarAsync(id, actId, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> PausarAsync(Guid id, Guid actId, HttpContext http, IConexionOperacion operacion, RegistrarActividades caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<MotivoDeActividadPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.actividad.pausar", c => caso.PausarAsync(id, actId, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> TerminarAsync(Guid id, Guid actId, HttpContext http, IConexionOperacion operacion, RegistrarActividades caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<TerminarActividadPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.actividad.terminar", c => caso.TerminarAsync(id, actId, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> CancelarAsync(Guid id, Guid actId, HttpContext http, IConexionOperacion operacion, RegistrarActividades caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<MotivoDeActividadPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.actividad.cancelar", c => caso.CancelarAsync(id, actId, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> CorregirAsync(Guid id, Guid actId, Guid tramoId, HttpContext http, IConexionOperacion operacion, RegistrarActividades caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CorregirTramoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.actividad.corregir_tramo", c => caso.CorregirTramoAsync(id, actId, tramoId, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> IncidenciaAsync(Guid id, HttpContext http, IConexionOperacion operacion, RegistrarActividades caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<IncidenciaPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.incidencia.registrar", c => caso.IncidenciaAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/ordenes/{id}/actividades/{r.Valor.Actividad.Id}", r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> TerminarTrabajoAsync(Guid id, HttpContext http, IConexionOperacion operacion, RegistrarActividades caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<TerminarTrabajoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.orden.terminar_trabajo", c => caso.TerminarTrabajoAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> CancelarLineaAsync(Guid id, Guid lineaId, HttpContext http, IConexionOperacion operacion, RegistrarActividades caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CancelarLineaPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.linea.cancelar", c => caso.CancelarLineaAsync(id, lineaId, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }
}
