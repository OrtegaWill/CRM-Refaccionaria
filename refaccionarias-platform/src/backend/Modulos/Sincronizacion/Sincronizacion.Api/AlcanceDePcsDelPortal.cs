using Microsoft.AspNetCore.Http;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Api;

/// <summary>
/// Alcance de las rutas de PCs y órdenes del portal (SPEC-SYN-003 §6; IT-656, sacado de <see cref="RutasDePcsYOrdenesDelPortal"/> en IT-691 para que lo
/// usen las rutas de alta, renombre, caja e historial). La empresa y la sucursal salen de la sesión (<see cref="IPermisosDelPortal"/>), nunca de la
/// petición: ajena, de otra organización o inexistente, 404 <c>core.no_existe</c>; visible sin el permiso, 403.
/// </summary>
public static class AlcanceDePcsDelPortal
{
    public static SesionDePortal Sesion(ISesionDePortalActual actual)
    {
        ArgumentNullException.ThrowIfNull(actual);
        return actual.Sesion ?? throw new InvalidOperationException("Ruta del portal sin el filtro de sesión.");
    }

    public static IResult SinPermiso(HttpContext http) =>
        RespuestasApi.ErrorDeRegla(http, new ErrorRegla(RespuestasApi.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal."));

    /// <summary>
    /// Como <see cref="RespuestasApi.ErrorDeRegla"/>, pero el enlace suspendido o por enlazar es 409 (SPEC-SYN-003 §6: «409 si el enlace no está activo»; IT-691), no
    /// 422: <c>syn.enlace.suspendido</c> y <c>syn.enlace.no_activo</c> (IT-825, <c>porEnlazar</c>) no terminan en un sufijo de conflicto.
    /// </summary>
    public static IResult Error(HttpContext http, ErrorRegla error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Codigo == ErroresSincronizacion.CodigoEnlaceSuspendido || error.Codigo == ErroresSincronizacion.CodigoEnlaceNoActivo
            ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, error)
            : RespuestasApi.ErrorDeRegla(http, error);
    }

    /// <summary>Respuesta de un caso de uso del portal con <see cref="Error"/> para el fallo.</summary>
    public static IResult Respuesta<T>(HttpContext http, Resultado<T> resultado, int estado = StatusCodes.Status200OK)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(resultado);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor, estado) : Error(http, resultado.Error!);
    }

    /// <summary>Las sucursales visibles de la sesión, cada una con su empresa y si tiene el permiso.</summary>
    public static async Task<List<(Guid EmpresaId, Guid SucursalId, bool ConPermiso)>> VisiblesAsync(
        SesionDePortal sesion, IPermisosDelPortal permisos, string permiso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(permisos);
        var visibles = new List<(Guid EmpresaId, Guid SucursalId, bool ConPermiso)>();
        foreach (var sucursalId in sesion.SucursalesPermitidas.Distinct().Order())
        {
            var alcance = await permisos.EnSucursalAsync(sesion, sucursalId, permiso, ct);
            if (alcance.Acceso != AccesoDelPortal.NoExiste)
            {
                visibles.Add((alcance.EmpresaId, sucursalId, alcance.Acceso == AccesoDelPortal.Permitido));
            }
        }

        return visibles;
    }

    /// <summary>Ubica el recurso entre las sucursales visibles: fuera de ellas, 404; en una sin el permiso, 403. Devuelve la sesión del caso de uso y la sucursal.</summary>
    public static async Task<(SesionDelPortal? Sesion, Guid SucursalId, IResult? Rechazo)> UbicarAsync(
        string entidad, string permiso, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos,
        Func<IReadOnlyCollection<(Guid EmpresaId, Guid SucursalId)>, Task<Guid?>> buscar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(buscar);
        var sesion = Sesion(actual);
        var visibles = await VisiblesAsync(sesion, permisos, permiso, ct);
        var sucursalId = await buscar([.. visibles.Select(v => (v.EmpresaId, v.SucursalId))]);
        if (sucursalId is not { } encontrada)
        {
            return (null, Guid.Empty, RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste(entidad)));
        }

        var visible = visibles.First(v => v.SucursalId == encontrada);
        return visible.ConPermiso
            ? (new SesionDelPortal(sesion.OrganizacionId, visible.EmpresaId, sesion.UsuarioId), encontrada, null)
            : (null, encontrada, SinPermiso(http));
    }
}
