using System.Globalization;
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
/// Hallazgos, borrador del presupuesto y sus líneas (SPEC-TAL-002 §6.1 punto 4; IT-498, OC-09); enviar, descartar, consultar e imprimir versiones (IT-508, OC-10). Leen, llaman al caso de
/// uso y responden; sin reglas. La autorización del cliente es de OC-11.
/// </summary>
internal static class RutasDePresupuesto
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        var limiteListas = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 4);
        grupo.MapGet("/ordenes/{id:guid}/hallazgos", ListarHallazgosAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapPost("/ordenes/{id:guid}/hallazgos", CrearHallazgoAsync).ConPermiso(PermisosDeTaller.DiagnosticoRegistrar).Idempotente().WithMetadata(limiteListas);
        grupo.MapPut("/ordenes/{id:guid}/hallazgos/{hallazgoId:guid}", EditarHallazgoAsync).ConPermiso(PermisosDeTaller.DiagnosticoRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/ordenes/{id:guid}/hallazgos/{hallazgoId:guid}/descartar", DescartarHallazgoAsync).ConPermiso(PermisosDeTaller.DiagnosticoRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/hallazgos/{hallazgoId:guid}/atender", AtenderHallazgoAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/ordenes/{id:guid}/presupuestos", CrearPresupuestoAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente().WithMetadata(limiteListas);
        grupo.MapPost("/ordenes/{id:guid}/lineas", AgregarLineaAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente().WithMetadata(limiteListas);
        grupo.MapPut("/ordenes/{id:guid}/lineas/{lineaId:guid}", EditarLineaAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente().WithMetadata(limiteListas);
        grupo.MapDelete("/ordenes/{id:guid}/lineas/{lineaId:guid}", RetirarLineaAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/ordenes/{id:guid}/presupuestos/{version}/enviar", EnviarAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/ordenes/{id:guid}/presupuestos/{version}/descartar", DescartarAsync).ConPermiso(PermisosDeTaller.PresupuestoElaborar).Idempotente().WithMetadata(limite);
        grupo.MapGet("/ordenes/{id:guid}/presupuestos", ListarPresupuestosAsync).ConPermiso(PermisosDeTaller.ImporteConsultar).LecturaHistorica();
        grupo.MapGet("/ordenes/{id:guid}/presupuestos/{version}", ObtenerPresupuestoAsync).ConPermiso(PermisosDeTaller.ImporteConsultar).LecturaHistorica();
        grupo.MapGet("/ordenes/{id:guid}/presupuestos/{version}/pdf", ImprimirAsync).ConPermiso(PermisosDeTaller.ImporteConsultar).LecturaHistorica();
    }

    /// <summary>La versión de la ruta, sin restricción de tipo para que el canal responda antes (AC_IT011_3 la rellena con un identificador). Lo que no es un número es la 0, que no existe: 404.</summary>
    private static int Numero(string version) => int.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static async Task<IResult> EnviarAsync(Guid id, string version, HttpContext http, IConexionOperacion operacion, EnviarPresupuesto caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<EnviarPresupuestoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.presupuesto.enviar", c => caso.EnviarAsync(id, Numero(version), peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> DescartarAsync(Guid id, string version, HttpContext http, IConexionOperacion operacion, EnviarPresupuesto caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<DescartarPresupuestoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.presupuesto.descartar", c => caso.DescartarAsync(id, Numero(version), peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> ListarPresupuestosAsync(Guid id, HttpContext http, ConsultarPresupuestos caso, CancellationToken ct)
    {
        var lista = await caso.ListarAsync(id, ct);
        return lista is null ? RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La orden")) : RespuestasApi.Json(new { elementos = lista });
    }

    private static async Task<IResult> ObtenerPresupuestoAsync(Guid id, string version, HttpContext http, ConsultarPresupuestos caso, CancellationToken ct)
    {
        var r = await caso.ObtenerAsync(id, Numero(version), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
    }

    private static async Task<IResult> ImprimirAsync(Guid id, string version, HttpContext http, ConsultarPresupuestos caso, CancellationToken ct)
    {
        var r = await caso.PdfAsync(id, Numero(version), ct);
        if (!r.EsCorrecto)
        {
            return RespuestasApi.ErrorDeRegla(http, r.Error!);
        }

        http.Response.Headers.ContentDisposition = $"inline; filename=\"{r.Valor.NombreDeArchivo}\"";
        return Results.Bytes(r.Valor.Contenido, "application/pdf");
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
