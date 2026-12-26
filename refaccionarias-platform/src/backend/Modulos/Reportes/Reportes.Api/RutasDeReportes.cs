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
        grupo.MapGet("/taller", TallerAsync).ConSesion();
        grupo.MapGet("/exportaciones", ListarExportacionesAsync).ConSesion();
        grupo.MapGet("/exportaciones/{id:guid}", EstadoDeExportacionAsync).ConSesion();
        grupo.MapGet("/exportaciones/{id:guid}/archivo", DescargarAsync).ConSesion();
        grupo.MapGet("/administracion/exportaciones", ExportacionesDeLaEmpresaAsync).ConSesion();
        grupo.MapGet("/{reporte}", ConsultarAsync).ConSesion();
        grupo.MapGet("/{reporte}/opciones/{filtro}", OpcionesAsync).ConSesion();
    }

    private static async Task<IResult> TallerAsync(HttpContext http, IContextoOperacion c, ConsultarTaller caso, CancellationToken ct)
    {
        // Solo se leen desde y hasta: empresa y sucursal salen de la sesión (BR-CORE-002).
        var parametros = http.Request.Query.Where(q => q.Key is "desde" or "hasta").ToDictionary(q => q.Key, q => q.Value.ToString(), StringComparer.Ordinal);
        try
        {
            return Responder(http, await caso.ConsultarAsync(c.SesionRequerida, parametros, ct));
        }
        catch (PeticionDeReporteMalFormadaException)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }
    }

    private static async Task<IResult> ConsultarAsync(string reporte, HttpContext http, IContextoOperacion c, ConsultarReportes caso, ExportarReportes exportar, CancellationToken ct)
    {
        // Ninguna ruta acepta empresaId ni sucursalId: salen de la sesión (BR-CORE-002).
        var parametros = http.Request.Query.Where(q => q.Key is not ("empresaId" or "sucursalId")).ToDictionary(q => q.Key, q => q.Value.ToString(), StringComparer.Ordinal);
        try
        {
            if (parametros.TryGetValue("formato", out var formato) && formato != "json")
            {
                return await ExportarAsync(reporte, parametros, http, c, exportar, ct);
            }

            return Responder(http, await caso.ConsultarAsync(c.SesionRequerida, reporte, parametros, ct));
        }
        catch (PeticionDeReporteMalFormadaException)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }
    }

    private static async Task<IResult> ExportarAsync(string reporte, Dictionary<string, string> parametros, HttpContext http, IContextoOperacion c, ExportarReportes exportar, CancellationToken ct)
    {
        var r = await exportar.SolicitarAsync(c.SesionRequerida, reporte, parametros, ct);
        if (!r.EsCorrecto)
        {
            return Responder(http, Resultado.Fallo<object>(r.Error!));
        }

        if (r.Valor.Encolada is { } e)
        {
            http.Response.Headers.Location = $"/api/v1/rep/exportaciones/{e.Id}";
            return RespuestasApi.Json(new { exportacionId = e.Id, estado = e.Estado }, StatusCodes.Status202Accepted);
        }

        return Archivo(http, r.Valor.Archivo!);
    }

    private static async Task<IResult> ListarExportacionesAsync(HttpContext http, IContextoOperacion c, ConsultarExportaciones caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return Responder(http, await caso.ListarAsync(c.SesionRequerida, pagina.Pagina, pagina.Tamano, ct));
    }

    /// <summary>
    /// Administración > Exportaciones (IT-892). Solo se leen los parámetros de la lista; cualquier otro, también <c>empresaId</c> o <c>sucursalId</c>, se ignora: la empresa y las sucursales
    /// permitidas salen de la sesión (BR-CORE-001, BR-CORE-002).
    /// </summary>
    private static async Task<IResult> ExportacionesDeLaEmpresaAsync(HttpContext http, IContextoOperacion c, ConsultarExportaciones caso, CancellationToken ct)
    {
        var parametros = http.Request.Query.Where(q => q.Key is "desde" or "hasta" or "usuario" or "sucursal" or "estado" or "reporte")
            .ToDictionary(q => q.Key, q => q.Value.ToString(), StringComparer.Ordinal);
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ConsultaDeExportaciones.TryLeer(parametros, out var consulta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return Responder(http, await caso.ListarDeLaEmpresaAsync(c.SesionRequerida, consulta, pagina.Pagina, pagina.Tamano, ct));
    }

    private static async Task<IResult> EstadoDeExportacionAsync(Guid id, HttpContext http, IContextoOperacion c, ConsultarExportaciones caso, CancellationToken ct) =>
        Responder(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct));

    private static async Task<IResult> DescargarAsync(Guid id, HttpContext http, IContextoOperacion c, ConsultarExportaciones caso, CancellationToken ct)
    {
        var r = await caso.DescargarAsync(c.SesionRequerida, id, ct);
        return r.EsCorrecto ? Archivo(http, r.Valor) : Responder(http, Resultado.Fallo<object>(r.Error!));
    }

    /// <summary>El archivo es del solicitante: se descarga, nunca se muestra ni se guarda en una caché.</summary>
    private static IResult Archivo(HttpContext http, ArchivoParaDescargar a)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.Stream(a.Contenido, a.TipoDeContenido, a.Nombre);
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

        return r.Error!.Codigo switch
        {
            ErroresReportes.CodigoModuloDeshabilitado or ErroresReportes.CodigoAlcanceNoPermitido => RespuestasApi.Error(http, StatusCodes.Status403Forbidden, RespuestasApi.TipoAcceso, r.Error),
            ErroresReportes.CodigoExportacionNoLista => RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, r.Error),
            ErroresReportes.CodigoExportacionCaducada => RespuestasApi.Error(http, StatusCodes.Status410Gone, RespuestasApi.TipoConflicto, r.Error),
            _ => RespuestasApi.ErrorDeRegla(http, r.Error),
        };
    }
}
