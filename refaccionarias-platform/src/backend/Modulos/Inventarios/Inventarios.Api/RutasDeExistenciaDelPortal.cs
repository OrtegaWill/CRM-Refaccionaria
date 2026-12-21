using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion;

namespace Plataforma.Inventarios.Api;

/// <summary>
/// <c>GET /portal/existencias?empresaId&amp;q&amp;conceptoId&amp;sucursalId&amp;pagina&amp;tamano</c> (SPEC-SYN-003 §6 y §7.4; IT-741): la existencia en red de uno o varios conceptos,
/// por sucursal y con su fecha. Solo lectura, con <c>inv.existencia.consultar</c> por sucursal; la cantidad exacta, además, con <c>inv.existencia.consultar_red_cantidad</c> de empresa.
/// Solo en el central, con el filtro de sesión completa del portal.
/// </summary>
public static class RutasDeExistenciaDelPortal
{
    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        grupo.MapGet("/existencias", ConsultarAsync);
    }

    private static async Task<IResult> ConsultarAsync(HttpContext http, ISesionDePortalActual actual, ExistenciaDelPortal caso, CancellationToken ct)
    {
        if (!ParametrosDeConsulta.TryGuid(http, "empresaId", out var empresa) || !ParametrosDeConsulta.TryGuid(http, "sucursalId", out var sucursal)
            || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !RespuestasApi.TryLeerPagina(http, out var pagina))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var sesion = actual.Sesion ?? throw new InvalidOperationException("Ruta del portal sin el filtro de sesión.");
        return RespuestasApi.Respuesta(http, await caso.ConsultarAsync(sesion, empresa, sucursal, concepto, ParametrosDeConsulta.Texto(http, "q"), pagina, ct));
    }
}
