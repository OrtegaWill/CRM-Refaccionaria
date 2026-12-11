using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Catalogo.Aplicacion;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Api;

/// <summary>Categorías, marcas, unidades de medida e impuestos (SPEC-CAT-001 §5.1, «Clasificaciones»). Se desactivan con <c>activo: false</c>; no se borran.</summary>
internal static class RutasDeClasificaciones
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        const string Consultar = PermisosDeCatalogo.ProductoConsultar;
        const string Administrar = PermisosDeCatalogo.ProductoAdministrar;

        grupo.MapGet("/categorias", async (HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryGuid(http, "padreId", out var padre) || !ParametrosDeConsulta.TryBooleano(http, "activo", out var activo)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Json(await caso.ListarCategoriasAsync(c.SesionRequerida, padre, activo, p, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapGet("/categorias/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerCategoriaAsync(c.SesionRequerida, id, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/categorias", async (HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            await Crear(http, "categorias", d => caso.CrearCategoriaAsync(c.SesionRequerida, d, ct), ct)).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
        grupo.MapPut("/categorias/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            await Editar(http, d => caso.EditarCategoriaAsync(c.SesionRequerida, id, d, ct), ct)).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);

        grupo.MapGet("/marcas", async (HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryBooleano(http, "activo", out var activo)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Json(await caso.ListarMarcasAsync(c.SesionRequerida, activo, p, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapGet("/marcas/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerMarcaAsync(c.SesionRequerida, id, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/marcas", async (HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            await Crear(http, "marcas", d => caso.CrearMarcaAsync(c.SesionRequerida, d, ct), ct)).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
        grupo.MapPut("/marcas/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            await Editar(http, d => caso.EditarMarcaAsync(c.SesionRequerida, id, d, ct), ct)).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);

        grupo.MapGet("/unidades", async (HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryBooleano(http, "activo", out var activo)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Json(await caso.ListarUnidadesAsync(c.SesionRequerida, activo, p, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapGet("/unidades/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerUnidadAsync(c.SesionRequerida, id, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/unidades", async (HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            await Crear(http, "unidades", d => caso.CrearUnidadAsync(c.SesionRequerida, d, ct), ct)).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
        grupo.MapPut("/unidades/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            await Editar(http, d => caso.EditarUnidadAsync(c.SesionRequerida, id, d, ct), ct)).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);

        grupo.MapGet("/impuestos", async (HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryBooleano(http, "activo", out var activo)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Json(await caso.ListarImpuestosAsync(c.SesionRequerida, activo, p, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapGet("/impuestos/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerImpuestoAsync(c.SesionRequerida, id, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/impuestos", async (HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            await Crear(http, "impuestos", d => caso.CrearImpuestoAsync(c.SesionRequerida, d, ct), ct)).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
        grupo.MapPut("/impuestos/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarClasificaciones caso, CancellationToken ct) =>
            await Editar(http, d => caso.EditarImpuestoAsync(c.SesionRequerida, id, d, ct), ct)).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> Crear<T>(HttpContext http, string recurso, Func<DatosDeClasificacion, Task<Plataforma.Compartido.Resultado<T>>> caso, CancellationToken ct)
        where T : notnull
    {
        var datos = await RespuestasApi.LeerAsync<DatosDeClasificacion>(http, ct);
        if (datos is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await caso(datos);
        return resultado.EsCorrecto
            ? RespuestasApi.Creado($"/api/v1/cat/{recurso}/{IdentificadorDe(resultado.Valor)}", resultado.Valor)
            : RespuestasApi.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> Editar<T>(HttpContext http, Func<DatosDeClasificacion, Task<Plataforma.Compartido.Resultado<T>>> caso, CancellationToken ct)
        where T : notnull
    {
        var datos = await RespuestasApi.LeerAsync<DatosDeClasificacion>(http, ct);
        return datos is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso(datos));
    }

    private static Guid IdentificadorDe(object dto) => dto switch
    {
        CategoriaDto c => c.Id,
        MarcaDto m => m.Id,
        UnidadDto u => u.Id,
        ImpuestoDto i => i.Id,
        _ => Guid.Empty,
    };
}
