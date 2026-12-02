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
/// Existencias de apertura (SPEC-INV-001 §5.1, DEC-129 punto 5): multiparte con <c>archivo</c>, <c>almacenId</c>, <c>simular</c> (obligatorio, sin valor por omisión) y, para aplicar,
/// la <c>huella</c> de la simulación; o JSON con <c>lineas</c>. La plantilla es un CSV con BOM.
/// </summary>
internal static class RutasDeApertura
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        const string Registrar = PermisosDeInventarios.MovimientoRegistrar;
        grupo.MapPost("/aperturas", CrearAsync).ConPermiso(Registrar).Idempotente().WithMetadata(new RequestSizeLimitAttribute(LectorDeApertura.BytesMaximos + 4096));
        grupo.MapGet("/aperturas/plantilla", () => Results.File(LectorDeApertura.Plantilla(), "text/csv; charset=utf-8", "plantilla-existencia-inicial.csv")).ConPermiso(Registrar);
    }

    private static async Task<IResult> CrearAsync(HttpContext http, IContextoOperacion contexto, CargarApertura caso, CancellationToken ct)
    {
        Plataforma.Compartido.Resultado<AperturaDto> resultado;
        if (http.Request.HasFormContentType)
        {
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

            if (formulario.Files["archivo"] is not { } archivo || !Guid.TryParse(formulario["almacenId"].ToString(), out var almacen))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            bool? simular = bool.TryParse(formulario["simular"].ToString(), out var s) ? s : null;
            using var memoria = new MemoryStream();
            await archivo.CopyToAsync(memoria, ct);
            resultado = await caso.DesdeArchivoAsync(contexto.SesionRequerida, almacen, simular, formulario["huella"].ToString(), memoria.ToArray(), ct);
        }
        else
        {
            var peticion = await RespuestasApi.LeerAsync<PeticionDeApertura>(http, ct);
            if (peticion is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            resultado = await caso.DesdeLineasAsync(contexto.SesionRequerida, peticion, ct);
        }

        return resultado.EsCorrecto ? RespuestasApi.Creado($"/api/v1/inv/aperturas/{resultado.Valor.Id}", resultado.Valor) : RespuestasApi.ErrorDeRegla(http, resultado.Error!);
    }
}
