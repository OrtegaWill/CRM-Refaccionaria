using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Api;

internal sealed record PeticionDeReintento(string? Nota);

internal sealed record PeticionDeResolucion(string? Resolucion, string? Nota);

/// <summary>
/// Rutas de la cola de revisión en el portal central (SPEC-SYN-003 §6, fila Revisión; SPEC-SYN-002 §8.4; FR-SYN-009; IT-654), con
/// <c>syn.revision.resolver</c>. La empresa y la sucursal de cada revisión salen del alcance de la sesión (<see cref="IPermisosDelPortal"/>), nunca de la
/// petición (D1): una revisión de otra organización, de una sucursal fuera del alcance o inexistente responde 404 <c>core.no_existe</c>; de una sucursal
/// visible sin el permiso, 403; cerrada u ocupada, 409. Sin <c>sucursalId</c>, la lista cubre todas las sucursales con el permiso (D2).
/// </summary>
public static class RutasDeRevisionDelPortal
{
    private const string Permiso = PermisosDeSincronizacion.RevisionResolver;
    private const int LimiteDeCuerpo = 4 * 1024;

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        var limite = new RequestSizeLimitAttribute(LimiteDeCuerpo);
        grupo.MapGet("/revisiones", ListarAsync);
        grupo.MapPost("/revisiones/{id:guid}/reintentar", ReintentarAsync).WithMetadata(limite);
        grupo.MapPost("/revisiones/{id:guid}/resolver", ResolverAsync).WithMetadata(limite);
    }

    private static SesionDePortal Sesion(ISesionDePortalActual actual) =>
        actual.Sesion ?? throw new InvalidOperationException("Ruta del portal sin el filtro de sesión.");

    private static IResult SinPermiso(HttpContext http) =>
        RespuestasApi.ErrorDeRegla(http, new ErrorRegla(RespuestasApi.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal."));

    /// <summary>Las sucursales visibles de la sesión, cada una con su empresa y si tiene el permiso.</summary>
    private static async Task<List<(Guid EmpresaId, Guid SucursalId, bool ConPermiso)>> VisiblesAsync(
        SesionDePortal sesion, IPermisosDelPortal permisos, CancellationToken ct)
    {
        var visibles = new List<(Guid EmpresaId, Guid SucursalId, bool ConPermiso)>();
        foreach (var sucursalId in sesion.SucursalesPermitidas.Distinct().Order())
        {
            var alcance = await permisos.EnSucursalAsync(sesion, sucursalId, Permiso, ct);
            if (alcance.Acceso != AccesoDelPortal.NoExiste)
            {
                visibles.Add((alcance.EmpresaId, sucursalId, alcance.Acceso == AccesoDelPortal.Permitido));
            }
        }

        return visibles;
    }

    private static async Task<IResult> ListarAsync(
        HttpContext http, Guid? sucursalId, string? motivo, ISesionDePortalActual actual, IPermisosDelPortal permisos, ConsultarRevisiones caso, CancellationToken ct)
    {
        var sesion = Sesion(actual);
        var visibles = await VisiblesAsync(sesion, permisos, ct);
        if (sucursalId is { } filtro)
        {
            visibles = [.. visibles.Where(v => v.SucursalId == filtro)];
            if (visibles.Count == 0)
            {
                return RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Sucursal"));
            }
        }

        var conPermiso = visibles.Where(v => v.ConPermiso).Select(v => (v.EmpresaId, v.SucursalId)).ToList();
        if (conPermiso.Count == 0 && visibles.Count > 0)
        {
            return SinPermiso(http);
        }

        return RespuestasApi.Json(new { elementos = await caso.EjecutarAsync(conPermiso, string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim(), ct) });
    }

    /// <summary>
    /// Ubica la revisión entre las sucursales visibles de la sesión: fuera de ellas, 404; en una sin el permiso, 403. Devuelve la sesión del caso de uso con
    /// la empresa de la sucursal de la revisión.
    /// </summary>
    private static async Task<(SesionDelPortal? Sesion, IResult? Rechazo)> AlcanceAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ConsultarRevisiones consulta, CancellationToken ct)
    {
        var sesion = Sesion(actual);
        var visibles = await VisiblesAsync(sesion, permisos, ct);
        var sucursalId = await consulta.SucursalDeAsync([.. visibles.Select(v => (v.EmpresaId, v.SucursalId))], id, ct);
        if (sucursalId is null)
        {
            return (null, RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Revisión")));
        }

        var visible = visibles.First(v => v.SucursalId == sucursalId);
        return visible.ConPermiso ? (new SesionDelPortal(sesion.OrganizacionId, visible.EmpresaId, sesion.UsuarioId), null) : (null, SinPermiso(http));
    }

    private static async Task<IResult> ReintentarAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ConsultarRevisiones consulta, ResolverRevision caso, CancellationToken ct)
    {
        var (sesion, rechazo) = await AlcanceAsync(id, http, actual, permisos, consulta, ct);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var peticion = await RespuestasApi.LeerAsync<PeticionDeReintento>(http, ct);
        return peticion is null
            ? RespuestasApi.PeticionMalFormada(http)
            : RutasComunes.Respuesta(http, await caso.EjecutarAsync(sesion!, id, ReglasDeAplicacion.Reintentar, peticion.Nota, ct));
    }

    /// <summary>Por ahora solo <c>descartar</c> (aceptar con marca un folio repetido queda fuera de IT-654).</summary>
    private static async Task<IResult> ResolverAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ConsultarRevisiones consulta, ResolverRevision caso, CancellationToken ct)
    {
        var (sesion, rechazo) = await AlcanceAsync(id, http, actual, permisos, consulta, ct);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var peticion = await RespuestasApi.LeerAsync<PeticionDeResolucion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return peticion.Resolucion != ReglasDeAplicacion.Descartar
            ? RutasComunes.ErrorDeRegla(http, ErroresSincronizacion.AccionDeRevisionNoValida())
            : RutasComunes.Respuesta(http, await caso.EjecutarAsync(sesion!, id, ReglasDeAplicacion.Descartar, peticion.Nota, ct));
    }
}
