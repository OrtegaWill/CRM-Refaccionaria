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
/// Política y precios de sucursal (SPEC-CAT-002 §5; IT-596). La política es de la empresa y la administra el central si hay enlace (<c>.EscrituraDelCentral()</c>, IT-596 D3);
/// el precio de sucursal es de la sucursal de la sesión: ningún cuerpo trae <c>sucursalId</c>.
/// </summary>
internal static class RutasDePreciosDeSucursal
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        const string Administrar = PermisosDeCatalogo.PrecioAdministrar;
        const string DeSucursal = PermisosDeCatalogo.PrecioSucursalAdministrar;

        grupo.MapGet("/politicas-precio-sucursal", ListarPoliticasAsync).ConPermiso(Administrar);
        grupo.MapPut("/politicas-precio-sucursal", FijarPoliticaAsync).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(limite);

        grupo.MapGet("/precios-sucursal", ListarAsync).ConPermiso(PermisosDeCatalogo.PrecioConsultar);
        grupo.MapGet("/precios-sucursal/fuera-de-politica", FueraDePoliticaAsync).ConPermiso(DeSucursal);
        grupo.MapPost("/precios-sucursal", DefinirAsync).ConPermiso(DeSucursal).Idempotente().WithMetadata(limite);
        grupo.MapPost("/precios-sucursal/{id:guid}/cancelar", CancelarAsync).ConPermiso(DeSucursal).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> ListarPoliticasAsync(HttpContext http, IContextoOperacion contexto, AdministrarPoliticasDePrecioSucursal caso, CancellationToken ct) =>
        !RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "listaPrecioId", out var lista)
            ? RespuestasApi.PeticionMalFormada(http)
            : RespuestasApi.Json(await caso.ListarAsync(contexto.SesionRequerida, lista, pagina, ct));

    private static async Task<IResult> FijarPoliticaAsync(HttpContext http, IContextoOperacion contexto, AdministrarPoliticasDePrecioSucursal caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDePoliticaDePrecioSucursal>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.FijarAsync(contexto.SesionRequerida, peticion, ct));
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion contexto, AdministrarPreciosDeSucursal caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !ParametrosDeConsulta.TryGuid(http, "listaPrecioId", out var lista)
            || !ParametrosDeConsulta.TryFecha(http, "vigenteEn", out var vigenteEn))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarAsync(contexto.SesionRequerida, concepto, lista, vigenteEn, pagina, ct));
    }

    private static async Task<IResult> FueraDePoliticaAsync(HttpContext http, IContextoOperacion contexto, AdministrarPreciosDeSucursal caso, CancellationToken ct) =>
        !RespuestasApi.TryLeerPagina(http, out var pagina)
            ? RespuestasApi.PeticionMalFormada(http)
            : RespuestasApi.Json(await caso.FueraDePoliticaAsync(contexto.SesionRequerida, pagina, ct));

    private static async Task<IResult> DefinirAsync(HttpContext http, IContextoOperacion contexto, AdministrarPreciosDeSucursal caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDePrecioDeSucursal>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await caso.DefinirAsync(contexto.SesionRequerida, peticion, ct);
        return resultado.EsCorrecto
            ? RespuestasApi.Creado($"/api/v1/cat/precios-sucursal?conceptoId={resultado.Valor.Precio.ConceptoId}&listaPrecioId={resultado.Valor.Precio.ListaPrecioId}", resultado.Valor)
            : RespuestasApi.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> CancelarAsync(Guid id, HttpContext http, IContextoOperacion contexto, AdministrarPreciosDeSucursal caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CancelacionDePrecio>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.CancelarAsync(contexto.SesionRequerida, id, peticion, ct));
    }
}
