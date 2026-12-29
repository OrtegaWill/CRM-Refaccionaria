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
/// Autorización del cliente: registrar y consultar, y el total de lo elegido antes de firmar (SPEC-TAL-002 §6.1 puntos 4 y 7; IT-519, OC-11). Leen, llaman al caso de uso y responden; sin reglas.
/// </summary>
internal static class RutasDeAutorizacion
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        var limiteListas = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 4);
        grupo.MapGet("/ordenes/{id:guid}/autorizaciones", ListarAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapPost("/ordenes/{id:guid}/autorizaciones", RegistrarAsync).ConPermiso(PermisosDeTaller.PresupuestoRegistrarAutorizacion).Idempotente().WithMetadata(limiteListas);
        grupo.MapPost("/ordenes/{id:guid}/presupuestos/{version}/calcular", CalcularAsync).ConPermiso(PermisosDeTaller.ImporteConsultar).WithMetadata(limite);
    }

    private static int Numero(string version) => int.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static async Task<IResult> RegistrarAsync(Guid id, HttpContext http, IConexionOperacion operacion, AutorizarPresupuesto caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<RegistrarAutorizacionPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.autorizacion.registrar", c => caso.RegistrarAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/ordenes/{id}/autorizaciones", r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }

    private static async Task<IResult> ListarAsync(Guid id, HttpContext http, AutorizarPresupuesto caso, CancellationToken ct)
    {
        var lista = await caso.ListarAsync(id, ct);
        return lista is null ? RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La orden")) : RespuestasApi.Json(new { elementos = lista });
    }

    /// <summary>Sin efecto ni idempotencia: solo calcula (L27).</summary>
    private static async Task<IResult> CalcularAsync(Guid id, string version, HttpContext http, AutorizarPresupuesto caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CalcularVersionPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.CalcularAsync(id, Numero(version), peticion, ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RutasDeOrdenes.Falla(http, r.Error!);
    }
}
