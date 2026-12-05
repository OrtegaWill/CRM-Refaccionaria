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
/// Productos por proveedor, compras y recepciones (SPEC-COM-001 §5.1). Una recepción no se edita ni se borra: no hay <c>PUT</c>, <c>PATCH</c> ni <c>DELETE</c> y esas rutas responden 405. Un identificador
/// ya registrado con otro contenido (<c>com.compra.ya_registrada</c>, <c>com.recepcion.ya_registrada</c>) responde 409 con el <c>id</c> al nivel del error (DEC-145 punto 4). Con COM apagado siguen respondiendo solo las lecturas marcadas como históricas (DEC-212); la sugerencia de compra no.
/// </summary>
internal static class RutasDeCompras
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        var limiteDeLineas = new RequestSizeLimitAttribute(1024 * 1024);

        grupo.MapGet("/productos-proveedor", ListarProductosAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).LecturaHistorica();
        grupo.MapGet("/productos-proveedor/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarProductosProveedor caso, CancellationToken ct) =>
            Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(PermisosDeCompras.CompraRegistrar).LecturaHistorica();
        grupo.MapPost("/productos-proveedor", CrearProductoAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPut("/productos-proveedor/{id:guid}", CambiarProductoAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limite);

        // Leer una compra lo pide quien la captura o quien recibe contra ella (el almacenista recibe sin ver costos): el caso de uso decide.
        grupo.MapGet("/compras", ListarComprasAsync).ConSesion().LecturaHistorica();
        grupo.MapGet("/compras/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarCompras caso, CancellationToken ct) =>
            Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConSesion().LecturaHistorica();
        grupo.MapPost("/compras", CrearCompraAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limiteDeLineas);
        grupo.MapPut("/compras/{id:guid}", CambiarCompraAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limiteDeLineas);
        grupo.MapPost("/compras/{id:guid}/cancelar", CancelarCompraAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/compras/{id:guid}/cerrar", CerrarCompraAsync).ConPermiso(PermisosDeCompras.CompraRegistrar).Idempotente().WithMetadata(limite);

        grupo.MapPost("/compras/{id:guid}/recepciones", RecibirAsync).ConPermiso(PermisosDeCompras.RecepcionRegistrar).Idempotente().WithMetadata(limiteDeLineas);
        grupo.MapGet("/compras/{id:guid}/recepciones", ListarRecepcionesAsync).ConPermiso(PermisosDeCompras.RecepcionRegistrar).LecturaHistorica();
        grupo.MapGet("/recepciones/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, RecibirCompras caso, CancellationToken ct) =>
            Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(PermisosDeCompras.RecepcionRegistrar).LecturaHistorica();
        grupo.MapPost("/recepciones/{id:guid}/corregir", CorregirAsync).ConPermiso(PermisosDeCompras.RecepcionRegistrar).Idempotente().WithMetadata(limiteDeLineas);

        grupo.MapPost("/devoluciones", DevolverAsync).ConPermiso(PermisosDeCompras.DevolucionRegistrar).Idempotente().WithMetadata(limiteDeLineas);
        grupo.MapGet("/devoluciones", ListarDevolucionesAsync).ConPermiso(PermisosDeCompras.DevolucionRegistrar).LecturaHistorica();
        grupo.MapGet("/devoluciones/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, DevolverAProveedores caso, CancellationToken ct) =>
            Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(PermisosDeCompras.DevolucionRegistrar).LecturaHistorica();

        grupo.MapGet("/sugerencia-compra", SugerirCompraAsync).ConPermiso(PermisosDeCompras.CompraRegistrar);

        // cat.costo.consultar es de CAT: el caso de uso lo comprueba (403) en lugar de declararlo como permiso de la ruta.
        grupo.MapGet("/costos-historial", ListarCostosAsync).ConSesion().LecturaHistorica();
    }

    private static IResult Respuesta<T>(HttpContext http, Resultado<T> r)
        where T : notnull =>
        r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);

    private static IResult Creado<T>(HttpContext http, Resultado<T> r, Func<T, string> ubicacion)
        where T : notnull =>
        r.EsCorrecto ? RespuestasApi.Creado(ubicacion(r.Valor), r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);

    // ---- productos por proveedor ----

    private static async Task<IResult> ListarProductosAsync(HttpContext http, IContextoOperacion c, AdministrarProductosProveedor caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "proveedorId", out var proveedor) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto)
            || !ParametrosDeConsulta.TryBooleano(http, "activo", out var activo))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return Respuesta(http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeProductosProveedor(proveedor, concepto, ParametrosDeConsulta.Texto(http, "q"), activo), pagina, ct));
    }

    private static async Task<IResult> CrearProductoAsync(HttpContext http, IContextoOperacion c, AdministrarProductosProveedor caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeProductoProveedor>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Creado(http, await caso.CrearAsync(c.SesionRequerida, peticion, ct), p => $"/api/v1/com/productos-proveedor/{p.Id}");
    }

    private static async Task<IResult> CambiarProductoAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarProductosProveedor caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<CambioDeProductoProveedor>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.CambiarAsync(c.SesionRequerida, id, peticion, campos, ct));
    }

    // ---- compras ----

    private static async Task<IResult> ListarComprasAsync(HttpContext http, IContextoOperacion c, AdministrarCompras caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "proveedorId", out var proveedor) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto)
            || !ParametrosDeConsulta.TryBooleano(http, "pendientesDeRecibir", out var pendientes) || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var filtro = new FiltroDeCompras(
            ParametrosDeConsulta.Texto(http, "folio"), proveedor, ParametrosDeConsulta.Texto(http, "estado"), ParametrosDeConsulta.Texto(http, "documentoProveedor"), concepto, pendientes == true, desde, hasta);
        return Respuesta(http, await caso.ListarAsync(c.SesionRequerida, filtro, pagina, ct));
    }

    private static async Task<IResult> CrearCompraAsync(HttpContext http, IContextoOperacion c, AdministrarCompras caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeCompra>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Creado(http, await caso.CrearAsync(c.SesionRequerida, peticion, ct), p => $"/api/v1/com/compras/{p.Id}");
    }

    private static async Task<IResult> CambiarCompraAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarCompras caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<CambioDeCompra>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.CambiarAsync(c.SesionRequerida, id, peticion, campos, ct));
    }

    private static async Task<IResult> CancelarCompraAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarCompras caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<AccionDeCompra>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.CancelarAsync(c.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> CerrarCompraAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarCompras caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<AccionDeCompra>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.CerrarAsync(c.SesionRequerida, id, peticion, ct));
    }

    // ---- recepciones ----

    private static async Task<IResult> RecibirAsync(Guid id, HttpContext http, IContextoOperacion c, RecibirCompras caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeRecepcion>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Creado(http, await caso.RecibirAsync(c.SesionRequerida, id, peticion, ct), r => $"/api/v1/com/recepciones/{r.Id}");
    }

    private static async Task<IResult> ListarRecepcionesAsync(Guid id, HttpContext http, IContextoOperacion c, RecibirCompras caso, CancellationToken ct) =>
        !RespuestasApi.TryLeerPagina(http, out var pagina) ? RespuestasApi.PeticionMalFormada(http) : Respuesta(http, await caso.ListarDeCompraAsync(c.SesionRequerida, id, pagina, ct));

    private static async Task<IResult> CorregirAsync(Guid id, HttpContext http, IContextoOperacion c, CorregirRecepciones caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeCorreccion>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Creado(http, await caso.CorregirAsync(c.SesionRequerida, id, peticion, ct), r => $"/api/v1/com/recepciones/{r.Id}");
    }

    // ---- devoluciones ----

    private static async Task<IResult> DevolverAsync(HttpContext http, IContextoOperacion c, DevolverAProveedores caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeDevolucion>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : Creado(http, await caso.DevolverAsync(c.SesionRequerida, peticion, ct), d => $"/api/v1/com/devoluciones/{d.Id}");
    }

    private static async Task<IResult> ListarDevolucionesAsync(HttpContext http, IContextoOperacion c, DevolverAProveedores caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "proveedorId", out var proveedor) || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde)
            || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return Respuesta(http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeDevoluciones(proveedor, desde, hasta), pagina, ct));
    }

    // ---- sugerencia de compra ----

    private static async Task<IResult> SugerirCompraAsync(HttpContext http, IContextoOperacion c, ConsultarSugerenciaDeCompra caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "almacenId", out var almacen) || !ParametrosDeConsulta.TryGuid(http, "categoriaId", out var categoria))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return Respuesta(http, await caso.ListarAsync(c.SesionRequerida, almacen, categoria, pagina, ct));
    }

    // ---- historial de costo ----

    private static async Task<IResult> ListarCostosAsync(HttpContext http, IContextoOperacion c, ConsultarCostosHistorial caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "proveedorId", out var proveedor) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return Respuesta(http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeCostos(proveedor, concepto, desde, hasta), pagina, ct));
    }
}
