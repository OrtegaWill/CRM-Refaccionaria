using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Automotriz.Aplicacion;
using Plataforma.Automotriz.Contratos;
using Plataforma.Automotriz.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Automotriz.Api;

/// <summary>Versiones del catálogo: carga del paquete, lista, detalle con errores paginados, activar y descartar (SPEC-AUT-001 §5.1; DEC-156). Sin borrado.</summary>
internal static class RutasDeVersiones
{
    /// <summary>Tope de la petición; el límite fino del paquete (comprimido y descomprimido) lo aplica el lector con sus parámetros.</summary>
    private const int CuerpoMaximo = 16 * 1024 * 1024;

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        const string Importar = PermisosDeAutomotriz.CatalogoImportar;
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        grupo.MapPost("/versiones", CargarAsync).ConPermiso(Importar).Idempotente().WithMetadata(new RequestSizeLimitAttribute(CuerpoMaximo));
        grupo.MapGet("/versiones", async (HttpContext http, IContextoOperacion c, AdministrarVersiones caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p)
                ? RespuestasApi.PeticionMalFormada(http)
                : Responder(http, await caso.ListarAsync(c.SesionRequerida, ParametrosDeConsulta.Texto(http, "estado"), p, ct))).ConPermiso(Importar);
        grupo.MapGet("/versiones/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarVersiones caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) ? RespuestasApi.PeticionMalFormada(http) : Responder(http, await caso.ObtenerAsync(c.SesionRequerida, id, p, ct))).ConPermiso(Importar);
        grupo.MapPost("/versiones/{id:guid}/activar", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarVersiones caso, CancellationToken ct) =>
        {
            var datos = await RespuestasApi.LeerAsync<DatosDeActivacion>(http, ct);
            return datos is null ? RespuestasApi.PeticionMalFormada(http) : Responder(http, await caso.ActivarAsync(c.SesionRequerida, id, datos, ct));
        }).ConPermiso(Importar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/versiones/{id:guid}/descartar", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarVersiones caso, CancellationToken ct) =>
        {
            var datos = await RespuestasApi.LeerAsync<DatosDeDescarte>(http, ct);
            return datos is null ? RespuestasApi.PeticionMalFormada(http) : Responder(http, await caso.DescartarAsync(c.SesionRequerida, id, datos, ct));
        }).ConPermiso(Importar).Idempotente().WithMetadata(limite);
    }

    /// <summary>«Pendiente» y «en proceso» son conflictos (409) aunque su código no termine en uno de los sufijos genéricos.</summary>
    private static IResult Responder<T>(HttpContext http, Resultado<T> r)
        where T : notnull =>
        !r.EsCorrecto && r.Error!.Codigo is ErroresAutomotriz.VersionPendiente or ErroresAutomotriz.VersionEnProceso
            ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, r.Error)
            : RespuestasApi.Respuesta(http, r);

    private static async Task<IResult> CargarAsync(HttpContext http, IContextoOperacion contexto, AdministrarVersiones caso, CancellationToken ct)
    {
        if (!http.Request.HasFormContentType)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        IFormCollection formulario;
        try
        {
            formulario = await http.Request.ReadFormAsync(ct);
        }
        catch (InvalidDataException)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }
        catch (BadHttpRequestException)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        if (!int.TryParse(formulario["numero"].ToString(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var numero) || formulario.Files["archivo"] is not { } archivo)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        byte[] contenido;
        using (var memoria = new MemoryStream())
        {
            await archivo.CopyToAsync(memoria, ct);
            contenido = memoria.ToArray();
        }

        var r = await caso.CargarAsync(contexto.SesionRequerida, numero, archivo.FileName, contenido, ct);
        if (!r.EsCorrecto)
        {
            return Responder(http, r);
        }

        return r.Valor.EnSegundoPlano ? RespuestasApi.Json(r.Valor.Version, StatusCodes.Status202Accepted) : r.Valor.Nueva ? RespuestasApi.Creado($"/api/v1/aut/versiones/{r.Valor.Version.Id}", r.Valor.Version) : RespuestasApi.Json(r.Valor.Version);
    }
}
