using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Api;

/// <summary>
/// Almacenes y ubicaciones (SPEC-INV-001 §5.1). Escribir pide <c>core.sucursal.administrar</c>, que es de CORE: un módulo solo puede declarar permisos propios, así que la ruta pide sesión
/// y el caso de uso comprueba ese permiso antes de hacer nada. Leer pide <c>inv.existencia.consultar</c> (DEC-122 punto 4). La empresa y la
/// sucursal salen de la sesión. No hay <c>DELETE</c>: se desactivan (405).
/// </summary>
internal static class RutasDeAlmacenes
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        const string Consultar = PermisosDeInventarios.ExistenciaConsultar;

        grupo.MapGet("/almacenes", ListarAsync).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapGet("/almacenes/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarAlmacenes caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/almacenes", CrearAsync).ConSesion().Idempotente().WithMetadata(limite);
        grupo.MapPut("/almacenes/{id:guid}", EditarAsync).ConSesion().Idempotente().WithMetadata(limite);

        grupo.MapGet("/ubicaciones", ListarUbicacionesAsync).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/ubicaciones", CrearUbicacionAsync).ConSesion().Idempotente().WithMetadata(limite);
        grupo.MapPut("/ubicaciones/{id:guid}", EditarUbicacionAsync).ConSesion().Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, AdministrarAlmacenes caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryBooleano(http, "activo", out var activo))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, activo, ParametrosDeConsulta.Texto(http, "tipo"), pagina, ct));
    }

    private static async Task<IResult> CrearAsync(HttpContext http, IContextoOperacion c, AdministrarAlmacenes caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeAlmacen>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.CrearAsync(c.SesionRequerida, peticion, ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/inv/almacenes/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
    }

    private static async Task<IResult> EditarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarAlmacenes caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeAlmacen>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EditarAsync(c.SesionRequerida, id, peticion with { Presentes = campos }, ct));
    }

    private static async Task<IResult> ListarUbicacionesAsync(HttpContext http, IContextoOperacion c, AdministrarAlmacenes caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "almacenId", out var almacen)
            || !ParametrosDeConsulta.TryGuid(http, "padreId", out var padre) || !ParametrosDeConsulta.TryBooleano(http, "activo", out var activo))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarUbicacionesAsync(c.SesionRequerida, almacen, padre, activo, pagina, ct));
    }

    private static async Task<IResult> CrearUbicacionAsync(HttpContext http, IContextoOperacion c, AdministrarAlmacenes caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeUbicacion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.CrearUbicacionAsync(c.SesionRequerida, peticion, ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/inv/ubicaciones/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
    }

    private static async Task<IResult> EditarUbicacionAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarAlmacenes caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeUbicacion>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EditarUbicacionAsync(c.SesionRequerida, id, peticion with { Presentes = campos }, ct));
    }
}
