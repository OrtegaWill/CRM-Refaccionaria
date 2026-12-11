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

/// <summary>Importación de conceptos (SPEC-CAT-001 §5.1): multiparte con <c>archivo</c> y <c>simular</c> (obligatorio, sin valor por omisión).</summary>
internal static class RutasDeImportaciones
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        const string Administrar = PermisosDeCatalogo.ProductoAdministrar;
        grupo.MapPost("/importaciones", CrearAsync).ConPermiso(Administrar).EscrituraDelCentral().Idempotente().WithMetadata(new RequestSizeLimitAttribute(ImportarConceptos.BytesMaximos + 4096));
        grupo.MapGet("/importaciones/plantilla", () => Results.File(LectorDePlantilla.Plantilla(), "text/csv; charset=utf-8", "plantilla-importacion.csv")).ConPermiso(Administrar);
        grupo.MapGet("/importaciones", async (HttpContext http, IContextoOperacion c, ConsultarImportaciones caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var pagina) ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Json(await caso.ListarAsync(c.SesionRequerida, pagina, ct))).ConPermiso(Administrar).LecturaHistorica();
        grupo.MapGet("/importaciones/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, ConsultarImportaciones caso, CancellationToken ct) =>
        {
            if (!RespuestasApi.TryLeerPagina(http, out var pagina))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.ObtenerAsync(c.SesionRequerida, id, pagina, ct);
            return RespuestasApi.Respuesta(http, r);
        }).ConPermiso(Administrar).LecturaHistorica();
    }

    private static async Task<IResult> CrearAsync(HttpContext http, IContextoOperacion contexto, ImportarConceptos caso, CancellationToken ct)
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

        byte[] contenido;
        using (var memoria = new MemoryStream())
        {
            await archivo.CopyToAsync(memoria, ct);
            contenido = memoria.ToArray();
        }

        // Opcional: el identificador que la terminal elige para consultar el avance mientras la petición sigue abierta (DEC-137, H7).
        Guid? idSolicitado = null;
        if (!string.IsNullOrWhiteSpace(formulario["id"].ToString()))
        {
            if (!Guid.TryParse(formulario["id"].ToString(), out var elegido))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            idSolicitado = elegido;
        }

        var resultado = await caso.EjecutarAsync(contexto.SesionRequerida, archivo.FileName, contenido, simular, formulario["huella"].ToString(), ct, idSolicitado);
        if (resultado.EsCorrecto && resultado.Valor.Estado == "procesando")
        {
            return RespuestasApi.Json(resultado.Valor, StatusCodes.Status202Accepted);
        }

        return resultado.EsCorrecto ? RespuestasApi.Creado($"/api/v1/cat/importaciones/{resultado.Valor.Id}", resultado.Valor) : RespuestasApi.ErrorDeRegla(http, resultado.Error!);
    }
}
