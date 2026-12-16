using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Catalogo.Aplicacion;
using Plataforma.Catalogo.Contratos;
using Plataforma.Catalogo.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Api;

/// <summary>
/// Bandeja de altas urgentes en el portal central, solo lectura (SPEC-SYN-003 §6 fila «Altas urgentes» y §7.3; SPEC-CAT-003 §6 paso 2; IT-687), con
/// <c>syn.revision.resolver</c> (D1). Las sucursales salen del alcance de la sesión del portal (<see cref="IPermisosDelPortal"/>), nunca de la petición:
/// <c>empresaId</c> y <c>sucursalId</c> solo filtran, y lo ajeno, de otra organización o inexistente responde 404 <c>core.no_existe</c>; de una sucursal
/// visible sin el permiso, 403 (D2: cada alta se ve por su sucursal de alta). El costo, solo con <c>cat.costo.consultar</c> en esa sucursal. El anfitrión
/// central aplica el filtro de sesión completa al grupo.
/// </summary>
public static class RutasDeAltasUrgentesDelPortal
{
    /// <summary>De SYN (SPEC-SYN-003 §6); CAT no referencia a SYN, por eso el texto.</summary>
    public const string Permiso = "syn.revision.resolver";

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        grupo.MapGet("/cat/altas-urgentes", ListarAsync);
        grupo.MapGet("/cat/altas-urgentes/{id:guid}", UnaAsync);
    }

    private static SesionDePortal Sesion(ISesionDePortalActual actual) =>
        actual.Sesion ?? throw new InvalidOperationException("Ruta del portal sin el filtro de sesión.");

    private static IResult SinPermiso(HttpContext http) =>
        RespuestasApi.ErrorDeRegla(http, new ErrorRegla(RespuestasApi.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal."));

    /// <summary>Las sucursales visibles de la sesión, cada una con su empresa, si tiene el permiso y si ve el costo.</summary>
    private static async Task<List<(SucursalDeRevision Sucursal, bool ConPermiso)>> VisiblesAsync(SesionDePortal sesion, IPermisosDelPortal permisos, CancellationToken ct)
    {
        var visibles = new List<(SucursalDeRevision, bool)>();
        foreach (var sucursalId in sesion.SucursalesPermitidas.Distinct().Order())
        {
            var alcance = await permisos.EnSucursalAsync(sesion, sucursalId, Permiso, ct);
            if (alcance.Acceso == AccesoDelPortal.NoExiste)
            {
                continue;
            }

            var conPermiso = alcance.Acceso == AccesoDelPortal.Permitido;
            var veCosto = conPermiso && (await permisos.EnSucursalAsync(sesion, sucursalId, PermisosDeCatalogo.CostoConsultar, ct)).Acceso == AccesoDelPortal.Permitido;
            visibles.Add((new SucursalDeRevision(alcance.EmpresaId, sucursalId, veCosto), conPermiso));
        }

        return visibles;
    }

    private static async Task<IResult> ListarAsync(
        HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, RevisarAltasUrgentes caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "empresaId", out var empresaId)
            || !ParametrosDeConsulta.TryGuid(http, "sucursalId", out var sucursalId))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var visibles = await VisiblesAsync(Sesion(actual), permisos, ct);
        if (empresaId is { } empresa)
        {
            visibles = [.. visibles.Where(v => v.Sucursal.EmpresaId == empresa)];
            if (visibles.Count == 0)
            {
                return RespuestasApi.ErrorDeRegla(http, ErroresCatalogo.NoExiste("Empresa"));
            }
        }

        if (sucursalId is { } sucursal)
        {
            visibles = [.. visibles.Where(v => v.Sucursal.SucursalId == sucursal)];
            if (visibles.Count == 0)
            {
                return RespuestasApi.ErrorDeRegla(http, ErroresCatalogo.NoExiste("Sucursal"));
            }
        }

        var conPermiso = visibles.Where(v => v.ConPermiso).Select(v => v.Sucursal).ToList();
        if (conPermiso.Count == 0 && visibles.Count > 0)
        {
            return SinPermiso(http);
        }

        var motivo = ParametrosDeConsulta.Texto(http, "motivo");
        return RespuestasApi.Respuesta(http, await caso.ListarAsync(conPermiso, string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim(), pagina, ct));
    }

    private static async Task<IResult> UnaAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, RevisarAltasUrgentes caso, CancellationToken ct)
    {
        var visibles = await VisiblesAsync(Sesion(actual), permisos, ct);
        var alta = await caso.UnaAsync([.. visibles.Select(v => v.Sucursal)], id, ct);
        if (alta is null)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresCatalogo.NoExiste("Concepto"));
        }

        return visibles.First(v => v.Sucursal.SucursalId == alta.SucursalId && v.Sucursal.EmpresaId == alta.EmpresaId).ConPermiso
            ? RespuestasApi.Json(alta)
            : SinPermiso(http);
    }
}
