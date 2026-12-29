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
/// Técnicos, bahías y asignaciones (SPEC-TAL-003 §6.1 punto 4; IT-399, OC-08). Los catálogos son de <c>tal.asignacion.administrar</c>; asignar y retirar también; leer las asignaciones de una orden,
/// de <c>tal.orden.consultar</c> (con el alcance del mecánico). Leen, llaman al caso de uso y responden; sin reglas.
/// </summary>
internal static class RutasDeAsignaciones
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        grupo.MapGet("/tecnicos", ListarTecnicosAsync).ConPermiso(PermisosDeTaller.AsignacionAdministrar).LecturaHistorica();
        grupo.MapGet("/tecnicos/usuarios-asignables", ListarUsuariosAsignablesAsync).ConPermiso(PermisosDeTaller.AsignacionAdministrar).LecturaHistorica();
        grupo.MapPost("/tecnicos", CrearTecnicoAsync).ConPermiso(PermisosDeTaller.AsignacionAdministrar).Idempotente().WithMetadata(limite);
        grupo.MapPut("/tecnicos/{id:guid}", EditarTecnicoAsync).ConPermiso(PermisosDeTaller.AsignacionAdministrar).Idempotente().WithMetadata(limite);
        grupo.MapGet("/bahias", ListarBahiasAsync).ConPermiso(PermisosDeTaller.AsignacionAdministrar).LecturaHistorica();
        grupo.MapPost("/bahias", CrearBahiaAsync).ConPermiso(PermisosDeTaller.AsignacionAdministrar).Idempotente().WithMetadata(limite);
        grupo.MapPut("/bahias/{id:guid}", EditarBahiaAsync).ConPermiso(PermisosDeTaller.AsignacionAdministrar).Idempotente().WithMetadata(limite);
        grupo.MapGet("/ordenes/{id:guid}/asignaciones", ListarAsignacionesAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapPost("/ordenes/{id:guid}/asignaciones", AsignarAsync).ConPermiso(PermisosDeTaller.AsignacionAdministrar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/ordenes/{id:guid}/asignaciones/{asignacionId:guid}/retirar", RetirarAsync).ConPermiso(PermisosDeTaller.AsignacionAdministrar).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> ListarTecnicosAsync(HttpContext http, TecnicosYBahias caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryBooleano(http, "activo", out var activo))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Json(await caso.ListarTecnicosAsync(activo, pagina, ct));
    }

    private static async Task<IResult> ListarUsuariosAsignablesAsync(HttpContext http, TecnicosYBahias caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Json(await caso.ListarUsuariosAsignablesAsync(ParametrosDeConsulta.Texto(http, "q"), pagina, ct));
    }

    private static async Task<IResult> CrearTecnicoAsync(HttpContext http, IConexionOperacion operacion, TecnicosYBahias caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<TecnicoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.tecnico.crear", c => caso.CrearTecnicoAsync(peticion, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/tecnicos/{resultado.Valor.Id}", resultado.Valor) : RutasDeOrdenes.Falla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarTecnicoAsync(Guid id, HttpContext http, IConexionOperacion operacion, TecnicosYBahias caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<TecnicoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var cambio = peticion with { Presentes = campos };
        var resultado = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.tecnico.editar", c => caso.EditarTecnicoAsync(id, cambio, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : RutasDeOrdenes.Falla(http, resultado.Error!);
    }

    private static async Task<IResult> ListarBahiasAsync(HttpContext http, TecnicosYBahias caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryBooleano(http, "activa", out var activa))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Json(await caso.ListarBahiasAsync(activa, pagina, ct));
    }

    private static async Task<IResult> CrearBahiaAsync(HttpContext http, IConexionOperacion operacion, TecnicosYBahias caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<BahiaPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.bahia.crear", c => caso.CrearBahiaAsync(peticion, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/bahias/{resultado.Valor.Id}", resultado.Valor) : RutasDeOrdenes.Falla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarBahiaAsync(Guid id, HttpContext http, IConexionOperacion operacion, TecnicosYBahias caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<BahiaPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var cambio = peticion with { Presentes = campos };
        var resultado = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.bahia.editar", c => caso.EditarBahiaAsync(id, cambio, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : RutasDeOrdenes.Falla(http, resultado.Error!);
    }

    private static async Task<IResult> ListarAsignacionesAsync(Guid id, HttpContext http, AsignarOrden caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var lista = await caso.ListarAsync(id, pagina, ct);
        return lista is null ? RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La orden")) : RespuestasApi.Json(lista);
    }

    private static async Task<IResult> AsignarAsync(Guid id, HttpContext http, IConexionOperacion operacion, AsignarOrden caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<AsignarPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var cambio = peticion with { Presentes = campos };
        var resultado = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.asignacion.asignar", c => caso.AsignarAsync(id, cambio, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/ordenes/{id}/asignaciones", resultado.Valor) : RutasDeOrdenes.Falla(http, resultado.Error!);
    }

    private static async Task<IResult> RetirarAsync(Guid id, Guid asignacionId, HttpContext http, IConexionOperacion operacion, AsignarOrden caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<RetirarPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.asignacion.retirar", c => caso.RetirarAsync(id, asignacionId, peticion, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : RutasDeOrdenes.Falla(http, resultado.Error!);
    }
}
