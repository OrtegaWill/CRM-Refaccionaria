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

/// <summary>Importación de clientes y proveedores (SPEC-TER-001 §14.2): multiparte con <c>archivo</c> y <c>simular</c> (obligatorio, sin valor por omisión).</summary>
internal static class RutasDeImportaciones
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        const string Importar = PermisosDeTerceros.TerceroImportar;
        grupo.MapPost("/importaciones", CrearAsync).ConPermiso(Importar).Idempotente().WithMetadata(new RequestSizeLimitAttribute(LectorDePlantillaDeTerceros.BytesMaximos + 4096));
        grupo.MapGet("/importaciones/plantilla", () => Results.File(LectorDePlantillaDeTerceros.Plantilla(), "text/csv; charset=utf-8", "plantilla-terceros.csv")).ConPermiso(Importar);
        grupo.MapGet("/importaciones", async (HttpContext http, IContextoOperacion c, ConsultarImportacionesDeTerceros caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var pagina) ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Json(await caso.ListarAsync(c.SesionRequerida, pagina, ct))).ConPermiso(Importar);
        grupo.MapGet("/importaciones/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, ConsultarImportacionesDeTerceros caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var pagina) ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, pagina, ct))).ConPermiso(Importar);
    }

    private static async Task<IResult> CrearAsync(HttpContext http, IContextoOperacion contexto, ImportarTerceros caso, CancellationToken ct)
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

        if (!bool.TryParse(formulario["simular"].ToString(), out var simular) || formulario.Files["archivo"] is not { } archivo)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        // Opcional: el identificador que la terminal elige para consultar el avance mientras la petición sigue abierta.
        Guid? idSolicitado = null;
        if (!string.IsNullOrWhiteSpace(formulario["id"].ToString()))
        {
            if (!Guid.TryParse(formulario["id"].ToString(), out var elegido))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            idSolicitado = elegido;
        }

        using var memoria = new MemoryStream();
        await archivo.CopyToAsync(memoria, ct);
        var resultado = await caso.EjecutarAsync(contexto.SesionRequerida, archivo.FileName, memoria.ToArray(), simular, formulario["huella"].ToString(), idSolicitado, ct);
        if (!resultado.EsCorrecto)
        {
            return RespuestasApi.ErrorDeRegla(http, resultado.Error!);
        }

        return resultado.Valor.Estado == "procesando"
            ? RespuestasApi.Json(resultado.Valor, StatusCodes.Status202Accepted)
            : RespuestasApi.Creado($"/api/v1/ter/importaciones/{resultado.Valor.Id}", resultado.Valor);
    }
}
