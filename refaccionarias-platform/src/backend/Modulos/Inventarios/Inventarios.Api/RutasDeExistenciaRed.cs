using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Api;

/// <summary>
/// <c>GET /inv/existencia-red?conceptoId&amp;q&amp;sucursalId</c> (SPEC-INV-003 §5.3, FR-INV-016): lo que otras sucursales de la empresa dicen tener, con su fecha. Pide <c>inv.existencia.consultar</c>;
/// la cantidad exacta, además, <c>inv.existencia.consultar_red_cantidad</c>. No tiene <c>LecturaHistorica</c> (una ruta nueva nace sin marca). Pide <c>conceptoId</c> o <c>q</c>: no se
/// lista toda la red sin filtro.
/// </summary>
internal static class RutasDeExistenciaRed
{
    public static void Mapear(IEndpointRouteBuilder grupo) =>
        grupo.MapGet("/existencia-red", ConsultarAsync).ConPermiso(PermisosDeInventarios.ExistenciaConsultar);

    private static async Task<IResult> ConsultarAsync(HttpContext http, ConsultarExistenciaRed caso, CancellationToken ct)
    {
        if (!ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !ParametrosDeConsulta.TryGuid(http, "sucursalId", out var sucursal) || !RespuestasApi.TryLeerPagina(http, out var pagina))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var q = ParametrosDeConsulta.Texto(http, "q");
        if (concepto is { } id)
        {
            return RespuestasApi.Respuesta(http, await caso.ObtenerAsync(id, sucursal, ct));
        }

        return string.IsNullOrWhiteSpace(q) ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, Plataforma.Compartido.Resultado.Correcto(await caso.BuscarAsync(q, sucursal, pagina, ct)));
    }
}
