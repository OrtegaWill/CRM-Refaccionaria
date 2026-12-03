using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Reportes.Aplicacion;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Api;

/// <summary>
/// <c>GET /rep</c> (reportes que el usuario puede abrir) y <c>GET /rep/{reporte}</c> (SPEC-REP-001 §6.1). Todas son lecturas: ninguna crea, cambia ni cancela un documento.
/// El permiso de cada reporte lo evalúa el caso de uso, porque hay uno general y uno de alcance propio.
/// </summary>
internal static class RutasDeReportes
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet(string.Empty, async (HttpContext http, IContextoOperacion c, ConsultarReportes caso, CancellationToken ct) =>
            Responder(http, await caso.ListarAsync(c.SesionRequerida, ct))).ConSesion();
        grupo.MapGet("/{reporte}", ConsultarAsync).ConSesion();
        grupo.MapGet("/{reporte}/opciones/{filtro}", OpcionesAsync).ConSesion();
    }

    private static async Task<IResult> ConsultarAsync(string reporte, HttpContext http, IContextoOperacion c, ConsultarReportes caso, CancellationToken ct)
    {
        // Ninguna ruta acepta empresaId ni sucursalId: salen de la sesión (BR-CORE-002).
        var parametros = http.Request.Query.Where(q => q.Key is not ("empresaId" or "sucursalId")).ToDictionary(q => q.Key, q => q.Value.ToString(), StringComparer.Ordinal);
        try
        {
            return Responder(http, await caso.ConsultarAsync(c.SesionRequerida, reporte, parametros, ct));
        }
        catch (PeticionDeReporteMalFormadaException)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }
    }

    private static async Task<IResult> OpcionesAsync(string reporte, string filtro, HttpContext http, IContextoOperacion c, ConsultarOpcionesDeReporte caso, CancellationToken ct)
    {
        var parametros = http.Request.Query.Where(q => q.Key is not ("empresaId" or "sucursalId")).ToDictionary(q => q.Key, q => q.Value.ToString(), StringComparer.Ordinal);
        try
        {
            return Responder(http, await caso.ConsultarAsync(c.SesionRequerida, reporte, filtro, parametros, ct));
        }
        catch (PeticionDeReporteMalFormadaException)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }
    }

    private static IResult Responder(HttpContext http, Resultado<object> r)
    {
        if (r.EsCorrecto)
        {
            return RespuestasApi.Json(r.Valor);
        }

        return r.Error!.Codigo is ErroresReportes.CodigoModuloDeshabilitado or ErroresReportes.CodigoAlcanceNoPermitido
            ? RespuestasApi.Error(http, StatusCodes.Status403Forbidden, RespuestasApi.TipoAcceso, r.Error)
            : RespuestasApi.ErrorDeRegla(http, r.Error);
    }
}
