using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Contratos;

namespace Plataforma.Sincronizacion.Api;

/// <summary>
/// <c>GET /api/v1/portal/pcs/{id}/historial?antesDe&amp;tamano</c> (IT-695; SPEC-SYN-003 §6), con <c>syn.dispositivo.administrar</c>: accesos, rechazos y
/// órdenes de la PC, del más reciente al más antiguo, con cursor opaco. PC fuera del alcance (otra empresa u organización, inexistente): 404; sin el permiso:
/// 403; <c>tamano</c> o <c>antesDe</c> inválidos: 422 <c>syn.datos_invalidos</c>. Siempre <c>Cache-Control: no-store</c> (lleva datos de personas).
/// </summary>
public static class RutasDeHistorialDePcDelPortal
{
    private const string Permiso = PermisosDeSincronizacion.DispositivoAdministrar;

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        grupo.MapGet("/pcs/{id:guid}/historial", HistorialAsync);
    }

    private static async Task<IResult> HistorialAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion, IReloj reloj,
        IAccesosDeSucursal accesos, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        var consulta = new ConsultarPcsYOrdenes(operacion, reloj);
        var (sesion, sucursalId, rechazo) = await AlcanceDePcsDelPortal.UbicarAsync(
            "PC", Permiso, http, actual, permisos, s => consulta.SucursalDePcAsync(s, id, ct), ct);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var consultaAntes = http.Request.Query.TryGetValue("antesDe", out var a) ? a.ToString() : null;
        var consultaTamano = http.Request.Query.TryGetValue("tamano", out var t) ? t.ToString() : null;
        var resultado = await new ConsultarHistorialDePc(operacion, accesos, reloj).EjecutarAsync(sesion!.EmpresaId, sucursalId, id, consultaAntes, consultaTamano, ct);
        return resultado.EsCorrecto
            ? RespuestasApi.Json(new { elementos = resultado.Valor.Elementos, siguiente = resultado.Valor.Siguiente })
            : RespuestasApi.ErrorDeRegla(http, resultado.Error!);
    }
}
