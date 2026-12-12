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

/// <summary>
/// Listas de precios y precios (SPEC-CAT-001 §5.1). No hay <c>PUT</c> ni <c>DELETE</c> de precio: un precio no se edita (BR-CAT-002) y uno
/// programado se cancela. Ninguna ruta toca documentos existentes.
/// </summary>
internal static class RutasDePrecios
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        const string Consultar = PermisosDeCatalogo.PrecioConsultar;
        const string Administrar = PermisosDeCatalogo.PrecioAdministrar;

        grupo.MapGet("/listas-precio", ListarListasAsync).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapGet("/listas-precio/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarListas caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/listas-precio", CrearListaAsync).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
        grupo.MapPut("/listas-precio/{id:guid}", EditarListaAsync).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);

        grupo.MapGet("/precios", ListarPreciosAsync).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/precios", DefinirAsync).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
        grupo.MapPost("/precios/cambio-masivo", CambiarMasivoAsync).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
        grupo.MapPost("/precios/{id:guid}/cancelar", CancelarAsync).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> ListarListasAsync(HttpContext http, IContextoOperacion contexto, AdministrarListas caso, CancellationToken ct) =>
        !RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryBooleano(http, "activa", out var activa)
            ? RespuestasApi.PeticionMalFormada(http)
            : RespuestasApi.Json(await caso.ListarAsync(contexto.SesionRequerida, activa, pagina, ct));

    private static async Task<IResult> CrearListaAsync(HttpContext http, IContextoOperacion contexto, AdministrarListas caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeLista>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await caso.CrearAsync(contexto.SesionRequerida, peticion, ct);
        return resultado.EsCorrecto ? RespuestasApi.Creado($"/api/v1/cat/listas-precio/{resultado.Valor.Id}", resultado.Valor) : RespuestasApi.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarListaAsync(Guid id, HttpContext http, IContextoOperacion contexto, AdministrarListas caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeLista>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EditarAsync(contexto.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> ListarPreciosAsync(HttpContext http, IContextoOperacion contexto, AdministrarPrecios caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !ParametrosDeConsulta.TryGuid(http, "listaPrecioId", out var lista)
            || !ParametrosDeConsulta.TryFecha(http, "vigenteEn", out var vigenteEn) || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarAsync(contexto.SesionRequerida, concepto, lista, vigenteEn, desde, hasta, pagina, ct));
    }

    private static async Task<IResult> DefinirAsync(HttpContext http, IContextoOperacion contexto, AdministrarPrecios caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDePrecio>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await caso.DefinirAsync(contexto.SesionRequerida, peticion, ct);
        return resultado.EsCorrecto
            ? RespuestasApi.Creado($"/api/v1/cat/precios?conceptoId={resultado.Valor.Precio.ConceptoId}&listaPrecioId={resultado.Valor.Precio.ListaPrecioId}", resultado.Valor)
            : RespuestasApi.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> CambiarMasivoAsync(HttpContext http, IContextoOperacion contexto, AdministrarPrecios caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeCambioMasivo>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.CambiarMasivoAsync(contexto.SesionRequerida, peticion, ct));
    }

    private static async Task<IResult> CancelarAsync(Guid id, HttpContext http, IContextoOperacion contexto, AdministrarPrecios caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CancelacionDePrecio>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.CancelarAsync(contexto.SesionRequerida, id, peticion, ct));
    }
}
