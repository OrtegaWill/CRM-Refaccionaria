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

/// <summary>
/// Hallazgos, borrador del presupuesto y sus líneas (SPEC-TAL-002 §6.1 punto 4; IT-498, OC-09). Leen, llaman al caso de uso y responden; sin reglas. Enviar, descartar, consultar e imprimir
/// versiones son de OC-10; la autorización del cliente, de OC-11.
/// </summary>
internal static class RutasDePresupuesto
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet("/ordenes/{id:guid}/hallazgos", ListarHallazgosAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapPost("/ordenes/{id:guid}/hallazgos", CrearHallazgoAsync).ConPermiso(PermisosDeTaller.DiagnosticoRegistrar).Idempotente();
        grupo.MapPut("/ordenes/{id:guid}/hallazgos/{hallazgoId:guid}", EditarHallazgoAsync).ConPermiso(PermisosDeTaller.DiagnosticoRegistrar).Idempotente();
        grupo.MapPost("/ordenes/{id:guid}/hallazgos/{hallazgoId:guid}/descartar", DescartarHallazgoAsync).ConPermiso(PermisosDeTaller.DiagnosticoRegistrar).Idempotente();
        grupo.MapPost("/hallazgos/{hallazgoId:guid}/atender", AtenderHallazgoAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente();
        grupo.MapPost("/ordenes/{id:guid}/presupuestos", CrearPresupuestoAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente();
        grupo.MapPost("/ordenes/{id:guid}/lineas", AgregarLineaAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente();
        grupo.MapPut("/ordenes/{id:guid}/lineas/{lineaId:guid}", EditarLineaAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente();
        grupo.MapDelete("/ordenes/{id:guid}/lineas/{lineaId:guid}", RetirarLineaAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente();
    }

    private static async Task<IResult> ListarHallazgosAsync(Guid id, HttpContext http, RegistrarHallazgos caso, CancellationToken ct)
    {
        var lista = await caso.ListarAsync(id, ct);
        return lista is null ? RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La orden")) : RespuestasApi.Json(new { elementos = lista });
    }

    private static async Task<IResult> CrearHallazgoAsync(Guid id, HttpContext http, IConexionOperacion operacion, RegistrarHallazgos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<HallazgoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.hallazgo.crear", c => caso.CrearAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/ordenes/{id}/hallazgos", r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> EditarHallazgoAsync(Guid id, Guid hallazgoId, HttpContext http, IConexionOperacion operacion, RegistrarHallazgos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<HallazgoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.hallazgo.editar", c => caso.EditarAsync(id, hallazgoId, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> DescartarHallazgoAsync(Guid id, Guid hallazgoId, HttpContext http, IConexionOperacion operacion, RegistrarHallazgos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<DescartarHallazgoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.hallazgo.descartar", c => caso.DescartarAsync(id, hallazgoId, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> AtenderHallazgoAsync(Guid hallazgoId, HttpContext http, IConexionOperacion operacion, RegistrarHallazgos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<AtenderHallazgoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.hallazgo.atender", c => caso.AtenderAsync(hallazgoId, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> CrearPresupuestoAsync(Guid id, HttpContext http, IConexionOperacion operacion, ElaborarPresupuesto caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CrearPresupuestoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.presupuesto.crear", c => caso.CrearAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/ordenes/{id}/presupuestos/{r.Valor.Version}", r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> AgregarLineaAsync(Guid id, HttpContext http, IConexionOperacion operacion, ElaborarPresupuesto caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<LineaPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.linea.agregar", c => caso.AgregarLineaAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/ordenes/{id}/presupuestos/{r.Valor.Version}", r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> EditarLineaAsync(Guid id, Guid lineaId, HttpContext http, IConexionOperacion operacion, ElaborarPresupuesto caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<LineaPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.linea.editar", c => caso.EditarLineaAsync(id, lineaId, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    /// <summary><c>DELETE</c> sin cuerpo: la versión de la orden viaja en <c>?version=</c>.</summary>
    private static async Task<IResult> RetirarLineaAsync(Guid id, Guid lineaId, HttpContext http, IConexionOperacion operacion, ElaborarPresupuesto caso, CancellationToken ct)
    {
        if (!ParametrosDeConsulta.TryEntero(http, "version", out var version))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.linea.retirar", c => caso.RetirarLineaAsync(id, lineaId, version, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }
}
