using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Compras.Aplicacion;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Contratos;

namespace Plataforma.Compras.Api;

/// <summary>
/// Orden de compra (SPEC-COM-002 §5.3). Todas piden <c>com.compra.registrar</c>; alta, cambio y confirmar exigen además <c>cat.costo.consultar</c>, que se comprueba antes de leer el cuerpo (403, no 400).
/// Confirmar responde 428 si el importe pasa del límite del usuario en <c>com.compra.autorizar</c> (lo lanza CORE). Un identificador ya registrado con otro contenido responde 409 con el <c>id</c> al nivel del error.
/// </summary>
internal static class RutasDeOrdenes
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        var limiteDeLineas = new RequestSizeLimitAttribute(1024 * 1024);

        grupo.MapGet("/ordenes", ListarAsync).ConPermiso(PermisosDeCompras.CompraRegistrar);
        grupo.MapGet("/ordenes/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarOrdenes caso, CancellationToken ct) =>
            Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(PermisosDeCompras.CompraRegistrar);
        grupo.MapPost("/ordenes", CrearAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limiteDeLineas);
        grupo.MapPut("/ordenes/{id:guid}", CambiarAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limiteDeLineas);
        grupo.MapPost("/ordenes/{id:guid}/confirmar", ConfirmarAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/ordenes/{id:guid}/enviar", EnviarAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/ordenes/{id:guid}/cancelar", CancelarAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/ordenes/{id:guid}/cerrar", CerrarAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limite);
    }

    private static IResult Respuesta<T>(HttpContext http, Resultado<T> r)
        where T : notnull =>
        r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, AdministrarOrdenes caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "proveedorId", out var proveedor) || !ParametrosDeConsulta.TryGuid(http, "requisicionId", out var requisicion)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var filtro = new FiltroDeOrdenes(ParametrosDeConsulta.Texto(http, "estado"), proveedor, ParametrosDeConsulta.Texto(http, "folio"), requisicion, desde, hasta);
        return Respuesta(http, await caso.ListarAsync(c.SesionRequerida, filtro, pagina, ct));
    }

    private static async Task<IResult> CrearAsync(HttpContext http, IContextoOperacion c, AdministrarOrdenes caso, CancellationToken ct)
    {
        if (await caso.ExigirCostoAsync(ct) is { } sinCosto)
        {
            return RespuestasApi.ErrorDeRegla(http, sinCosto);
        }

        var peticion = await RespuestasApi.LeerAsync<PeticionDeOrden>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.CrearAsync(c.SesionRequerida, peticion, ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/com/ordenes/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
    }

    private static async Task<IResult> CambiarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarOrdenes caso, CancellationToken ct)
    {
        if (await caso.ExigirCostoAsync(ct) is { } sinCosto)
        {
            return RespuestasApi.ErrorDeRegla(http, sinCosto);
        }

        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<CambioDeOrden>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.CambiarAsync(c.SesionRequerida, id, peticion, campos, ct));
    }

    private static async Task<IResult> ConfirmarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarOrdenes caso, CancellationToken ct)
    {
        if (await caso.ExigirCostoAsync(ct) is { } sinCosto)
        {
            return RespuestasApi.ErrorDeRegla(http, sinCosto);
        }

        var peticion = await RespuestasApi.LeerAsync<ConfirmacionDeOrden>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.ConfirmarAsync(c.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> EnviarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarOrdenes caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<EnvioDeOrden>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.EnviarAsync(c.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> CancelarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarOrdenes caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<AccionDeOrden>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.CancelarAsync(c.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> CerrarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarOrdenes caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<AccionDeOrden>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.CerrarAsync(c.SesionRequerida, id, peticion, ct));
    }
}
