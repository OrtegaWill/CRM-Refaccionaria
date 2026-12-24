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
/// Traspasos entre almacenes, mínimos y máximos, resurtido y productos sin movimiento (SPEC-INV-002 §5.1, DEC-129 punto 7): enviar pide <c>inv.traspaso.solicitar</c>, rechazar,
/// <c>inv.traspaso.autorizar</c>; recibir y cerrar, <c>inv.traspaso.recibir</c> (cerrar un traspaso a otra sucursal pide <c>inv.traspaso.autorizar</c> y lo revisa el caso de uso). Leer un traspaso pide cualquiera de los tres. Sin <c>DELETE</c>: 405.
/// </summary>
internal static class RutasDeTraspasosYReposicion
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);

        grupo.MapGet("/traspasos", ListarAsync).ConSesion().LecturaHistorica();
        grupo.MapGet("/traspasos/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarTraspasos caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConSesion().LecturaHistorica();
        grupo.MapPost("/traspasos", SolicitarAsync).ConPermiso(PermisosDeInventarios.TraspasoSolicitar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/traspasos/{id:guid}/autorizar", (Guid id, HttpContext http, IContextoOperacion c, AdministrarTraspasos caso, CancellationToken ct) => ResolverAsync(id, true, http, c, caso, ct))
            .ConPermiso(PermisosDeInventarios.TraspasoAutorizar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/traspasos/{id:guid}/rechazar", (Guid id, HttpContext http, IContextoOperacion c, AdministrarTraspasos caso, CancellationToken ct) => ResolverAsync(id, false, http, c, caso, ct))
            .ConPermiso(PermisosDeInventarios.TraspasoAutorizar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/traspasos/{id:guid}/enviar", EnviarAsync).ConPermiso(PermisosDeInventarios.TraspasoSolicitar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/traspasos/{id:guid}/recibir", RecibirAsync).ConPermiso(PermisosDeInventarios.TraspasoRecibir).Idempotente().WithMetadata(limite);
        grupo.MapPost("/traspasos/{id:guid}/cerrar", CerrarAsync).ConSesion().Idempotente().WithMetadata(limite);

        grupo.MapGet("/productos-almacen", ListarProductosAsync).ConPermiso(PermisosDeInventarios.MovimientoRegistrar);
        grupo.MapPut("/productos-almacen", GuardarProductoAsync).ConPermiso(PermisosDeInventarios.MovimientoRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapGet("/resurtido", ResurtidoAsync).ConPermiso(PermisosDeInventarios.ExistenciaConsultar);
        grupo.MapGet("/sin-movimiento", SinMovimientoAsync).ConPermiso(PermisosDeInventarios.ExistenciaConsultar);
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, AdministrarTraspasos caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "almacenOrigenId", out var origen) || !ParametrosDeConsulta.TryGuid(http, "almacenDestinoId", out var destino)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeTraspasos(ParametrosDeConsulta.Texto(http, "estado"), origen, destino, desde, hasta, ParametrosDeConsulta.Texto(http, "destino")), pagina, ct));
    }

    private static async Task<IResult> SolicitarAsync(HttpContext http, IContextoOperacion c, AdministrarTraspasos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeTraspaso>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.SolicitarAsync(c.SesionRequerida, peticion, ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/inv/traspasos/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
    }

    private static async Task<IResult> ResolverAsync(Guid id, bool autorizar, HttpContext http, IContextoOperacion c, AdministrarTraspasos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeAccionDeTraspaso>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.ResolverAsync(c.SesionRequerida, id, autorizar, peticion, ct));
    }

    private static async Task<IResult> EnviarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarTraspasos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeEnvio>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EnviarAsync(c.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> RecibirAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarTraspasos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeRecepcion>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.RecibirAsync(c.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> CerrarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarTraspasos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeAccionDeTraspaso>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.CerrarAsync(c.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> ListarProductosAsync(HttpContext http, IContextoOperacion c, AdministrarReposicion caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !ParametrosDeConsulta.TryGuid(http, "almacenId", out var almacen))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, concepto, almacen, ParametrosDeConsulta.Texto(http, "q"), pagina, ct));
    }

    private static async Task<IResult> GuardarProductoAsync(HttpContext http, IContextoOperacion c, AdministrarReposicion caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeProductoAlmacen>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarAsync(c.SesionRequerida, peticion with { Presentes = campos }, ct));
    }

    private static async Task<IResult> ResurtidoAsync(HttpContext http, IContextoOperacion c, AdministrarReposicion caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "almacenId", out var almacen) || !ParametrosDeConsulta.TryGuid(http, "categoriaId", out var categoria))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarResurtidoAsync(c.SesionRequerida, almacen, categoria, pagina, ct));
    }

    private static async Task<IResult> SinMovimientoAsync(HttpContext http, IContextoOperacion c, AdministrarReposicion caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "almacenId", out var almacen) || !ParametrosDeConsulta.TryGuid(http, "categoriaId", out var categoria)
            || !ParametrosDeConsulta.TryEntero(http, "dias", out var dias))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarSinMovimientoAsync(c.SesionRequerida, dias, almacen, categoria, pagina, ct));
    }
}
