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
/// Listas de verificación, campos obligatorios de la recepción y borradores de recepción (SPEC-TAL-001 §6.1 punto 4). Leer lo configurado es de quien consulta (la recepción lo necesita);
/// configurarlo, de <c>tal.asignacion.administrar</c>. Los borradores son de quien abre órdenes y solo los propios.
/// </summary>
internal static class RutasDeConfiguracionYBorradores
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limiteChico = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 4);
        grupo.MapGet("/listas-verificacion", ListarAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapGet("/listas-verificacion/{id:guid}", ObtenerAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapPost("/listas-verificacion", CrearAsync).ConPermiso(PermisosDeTaller.AsignacionAdministrar).Idempotente().WithMetadata(limite);
        grupo.MapPut("/listas-verificacion/{id:guid}", EditarAsync).ConPermiso(PermisosDeTaller.AsignacionAdministrar).Idempotente().WithMetadata(limite);
        grupo.MapGet("/campos-recepcion/{tipoUnidadId:guid}", CamposAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapPut("/campos-recepcion/{tipoUnidadId:guid}", GuardarCamposAsync).ConPermiso(PermisosDeTaller.AsignacionAdministrar).Idempotente().WithMetadata(limite);
        grupo.MapGet("/recepciones-borrador", ListarBorradoresAsync).ConPermiso(PermisosDeTaller.OrdenAbrir).LecturaHistorica();
        grupo.MapPut("/recepciones-borrador/{id:guid}", GuardarBorradorAsync).ConPermiso(PermisosDeTaller.OrdenAbrir).Idempotente().WithMetadata(limite);
        grupo.MapDelete("/recepciones-borrador/{id:guid}", BorrarBorradorAsync).ConPermiso(PermisosDeTaller.OrdenAbrir).Idempotente().WithMetadata(limiteChico);
    }

    private static async Task<IResult> ListarAsync(HttpContext http, AdministrarListas caso, CancellationToken ct)
    {
        var momento = ParametrosDeConsulta.Texto(http, "momento");
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryBooleano(http, "activa", out var activa) || !ParametrosDeConsulta.TryGuid(http, "tipoUnidadId", out var tipo)
            || momento is not (null or "ingreso" or "calidad"))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Json(await caso.ListarAsync(momento, activa, tipo, pagina, ct));
    }

    private static async Task<IResult> ObtenerAsync(Guid id, HttpContext http, AdministrarListas caso, CancellationToken ct)
    {
        var lista = await caso.ObtenerAsync(id, ct);
        return lista is null ? RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La lista de verificación")) : RespuestasApi.Json(lista);
    }

    private static async Task<IResult> CrearAsync(HttpContext http, IConexionOperacion operacion, AdministrarListas caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<ListaPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.lista.crear", c => caso.CrearAsync(null, peticion, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Creado($"/api/v1/tal/listas-verificacion/{resultado.Valor.Id}", resultado.Valor) : RutasDeOrdenes.Falla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarAsync(Guid id, HttpContext http, IConexionOperacion operacion, AdministrarListas caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<ListaPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.lista.editar", c => caso.EditarAsync(id, peticion, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : RutasDeOrdenes.Falla(http, resultado.Error!);
    }

    private static async Task<IResult> CamposAsync(Guid tipoUnidadId, HttpContext http, AdministrarListas caso, CancellationToken ct)
    {
        var campos = await caso.CamposAsync(tipoUnidadId, ct);
        return campos is null ? RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("El tipo de unidad")) : RespuestasApi.Json(campos);
    }

    private static async Task<IResult> GuardarCamposAsync(Guid tipoUnidadId, HttpContext http, IConexionOperacion operacion, AdministrarListas caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CamposPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.campos.guardar", c => caso.GuardarCamposAsync(tipoUnidadId, peticion, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : RutasDeOrdenes.Falla(http, resultado.Error!);
    }

    private static async Task<IResult> ListarBorradoresAsync(Borradores caso, CancellationToken ct) => RespuestasApi.Json(await caso.ListarAsync(ct));

    private static async Task<IResult> GuardarBorradorAsync(Guid id, HttpContext http, IConexionOperacion operacion, Borradores caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<BorradorPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.borrador.guardar", c => caso.GuardarAsync(id, peticion, c), ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : RutasDeOrdenes.Falla(http, resultado.Error!);
    }

    private static async Task<IResult> BorrarBorradorAsync(Guid id, HttpContext http, IConexionOperacion operacion, Borradores caso, CancellationToken ct)
    {
        var resultado = await ReintentoDeOperacion.EjecutarAsync(operacion, "tal.borrador.borrar", (_, c) => operacion.EjecutarAsync(x => caso.BorrarAsync(id, x), c), null, ct);
        return resultado.EsCorrecto ? RespuestasApi.SinContenido() : RutasDeOrdenes.Falla(http, resultado.Error!);
    }
}
