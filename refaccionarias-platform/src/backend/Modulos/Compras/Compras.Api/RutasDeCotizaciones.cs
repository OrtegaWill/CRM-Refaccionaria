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
/// Cotizaciones de proveedor y su comparación (SPEC-COM-002 §5.2). Todas piden <c>com.compra.registrar</c>; <c>cat.costo.consultar</c> lo comprueba el caso de uso (403), salvo en descartar, que no
/// devuelve costos sin él. La ruta fija <c>/comparacion</c> va antes que <c>/{id}</c>. Un identificador ya registrado con otro contenido responde 409 con el <c>id</c> al nivel del error.
/// </summary>
internal static class RutasDeCotizaciones
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        var limiteDeLineas = new RequestSizeLimitAttribute(1024 * 1024);

        grupo.MapGet("/cotizaciones-proveedor", ListarAsync).ConPermiso(PermisosDeCompras.CompraRegistrar);
        grupo.MapGet("/cotizaciones-proveedor/comparacion", CompararAsync).ConPermiso(PermisosDeCompras.CompraRegistrar);
        grupo.MapGet("/cotizaciones-proveedor/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarCotizaciones caso, CancellationToken ct) =>
            Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(PermisosDeCompras.CompraRegistrar);
        grupo.MapPost("/cotizaciones-proveedor", CrearAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limiteDeLineas);
        grupo.MapPost("/cotizaciones-proveedor/{id:guid}/descartar", DescartarAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limite);
    }

    private static IResult Respuesta<T>(HttpContext http, Resultado<T> r)
        where T : notnull =>
        r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, AdministrarCotizaciones caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "proveedorId", out var proveedor) || !ParametrosDeConsulta.TryGuid(http, "requisicionId", out var requisicion)
            || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !ParametrosDeConsulta.TryBooleano(http, "vigentes", out var vigentes))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return Respuesta(http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeCotizaciones(proveedor, requisicion, concepto, vigentes == true), pagina, ct));
    }

    private static async Task<IResult> CompararAsync(HttpContext http, IContextoOperacion c, AdministrarCotizaciones caso, CancellationToken ct)
    {
        if (!ParametrosDeConsulta.TryGuid(http, "requisicionId", out var requisicion) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return Respuesta(http, await caso.CompararAsync(c.SesionRequerida, requisicion, concepto, ct));
    }

    private static async Task<IResult> CrearAsync(HttpContext http, IContextoOperacion c, AdministrarCotizaciones caso, CancellationToken ct)
    {
        if (await caso.ExigirCostoAsync(ct) is { } sinCosto)
        {
            return RespuestasApi.ErrorDeRegla(http, sinCosto);
        }

        var peticion = await RespuestasApi.LeerAsync<PeticionDeCotizacion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.CrearAsync(c.SesionRequerida, peticion, ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/com/cotizaciones-proveedor/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
    }

    private static async Task<IResult> DescartarAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarCotizaciones caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<AccionDeCotizacion>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.DescartarAsync(c.SesionRequerida, id, peticion, ct));
    }
}
