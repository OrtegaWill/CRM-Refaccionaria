using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Aplicacion;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Terceros.Api;

/// <summary>Unidades del cliente y tipos de unidad (SPEC-TER-001 §5.1). Escribir exige <c>ter.unidad.administrar</c>; leer, <c>ter.tercero.consultar</c>. No existe <c>DELETE</c> de unidad (405).</summary>
internal static class RutasDeUnidades
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        const string Consultar = PermisosDeTerceros.TerceroConsultar;
        const string Administrar = PermisosDeTerceros.UnidadAdministrar;

        grupo.MapGet("/unidades", ListarAsync).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapGet("/unidades/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarUnidades caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapGet("/unidades/{id:guid}/propietarios", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarUnidades caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.PropietariosAsync(c.SesionRequerida, id, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/unidades", async (HttpContext http, IContextoOperacion c, AdministrarUnidades caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeUnidad>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CrearAsync(c.SesionRequerida, p, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/ter/unidades/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Administrar).Idempotente().WithMetadata(limite);
        grupo.MapPut("/unidades/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarUnidades caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeUnidad>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EditarAsync(c.SesionRequerida, id, p, ct));
        }).ConPermiso(Administrar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/unidades/{id:guid}/cambiar-propietario", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarUnidades caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeCambioDePropietario>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.CambiarPropietarioAsync(c.SesionRequerida, id, p, ct));
        }).ConPermiso(Administrar).Idempotente().WithMetadata(limite);

        grupo.MapGet("/tipos-unidad", async (HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryBooleano(http, "activo", out var activo)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Json(await caso.ListarTiposAsync(c.SesionRequerida, activo, p, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/tipos-unidad", async (HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeClasificacion>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CrearTipoAsync(c.SesionRequerida, p, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/ter/tipos-unidad/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Administrar).Idempotente().WithMetadata(limite);
        grupo.MapPut("/tipos-unidad/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeClasificacion>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EditarTipoAsync(c.SesionRequerida, id, p, ct));
        }).ConPermiso(Administrar).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion contexto, AdministrarUnidades caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "clienteId", out var cliente) || !ParametrosDeConsulta.TryGuid(http, "tipoUnidadId", out var tipo))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var filtro = new FiltroDeUnidades(ParametrosDeConsulta.Texto(http, "identificador"), cliente, tipo, ParametrosDeConsulta.Texto(http, "estado"), ParametrosDeConsulta.Texto(http, "q"));
        return RespuestasApi.Respuesta(http, await caso.ListarAsync(contexto.SesionRequerida, filtro, pagina, ct));
    }
}
