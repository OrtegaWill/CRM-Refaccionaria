using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Api;

/// <summary>
/// PCs y órdenes en el portal central (SPEC-SYN-003 §6, filas PCs y Órdenes; SPEC-SYN-002 §10; IT-656). PCs con <c>syn.dispositivo.administrar</c>:
/// <c>GET /sucursales/{id}/pcs</c> y <c>POST /pcs/{id}/suspender|revocar</c> → 202 con la orden (revocar repite el segundo factor, D3). Órdenes con
/// <c>syn.enlace.administrar</c>: <c>GET /ordenes?sucursalId&amp;estado</c> y <c>DELETE /ordenes/{id}</c>. La empresa y la sucursal salen del alcance de
/// la sesión (<see cref="IPermisosDelPortal"/>), nunca de la petición: ajena, de otra organización o inexistente, 404 <c>core.no_existe</c>; visible sin
/// el permiso, 403. Los casos de uso se arman aquí con sus dependencias (no piden registro propio).
/// </summary>
public static class RutasDePcsYOrdenesDelPortal
{
    private const string PermisoDePcs = PermisosDeSincronizacion.DispositivoAdministrar;
    private const string PermisoDeOrdenes = PermisosDeSincronizacion.EnlaceAdministrar;
    private const int LimiteDeCuerpo = 1024;

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        var limite = new RequestSizeLimitAttribute(LimiteDeCuerpo);
        grupo.MapGet("/sucursales/{id:guid}/pcs", PcsAsync);
        grupo.MapPost("/pcs/{id:guid}/suspender", (Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion,
            IReloj reloj, EmitirOrden emitir, CancellationToken ct) => OrdenarAsync(id, TiposDeOrden.SuspenderPc, http, actual, permisos, operacion, reloj, emitir, ct))
            .WithMetadata(limite);
        grupo.MapPost("/pcs/{id:guid}/revocar", (Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion,
            IReloj reloj, EmitirOrden emitir, CancellationToken ct) => OrdenarAsync(id, TiposDeOrden.RevocarPc, http, actual, permisos, operacion, reloj, emitir, ct))
            .WithMetadata(limite).WithMetadata(ConfirmacionRecienteDelPortal.Instancia);
        grupo.MapGet("/ordenes", OrdenesAsync);
        grupo.MapDelete("/ordenes/{id:guid}", CancelarAsync).WithMetadata(limite);
    }

    private static SesionDePortal Sesion(ISesionDePortalActual actual) =>
        actual.Sesion ?? throw new InvalidOperationException("Ruta del portal sin el filtro de sesión.");

    private static IResult SinPermiso(HttpContext http) =>
        RespuestasApi.ErrorDeRegla(http, new ErrorRegla(RespuestasApi.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal."));

    /// <summary>Las sucursales visibles de la sesión, cada una con su empresa y si tiene el permiso.</summary>
    private static async Task<List<(Guid EmpresaId, Guid SucursalId, bool ConPermiso)>> VisiblesAsync(
        SesionDePortal sesion, IPermisosDelPortal permisos, string permiso, CancellationToken ct)
    {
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
    private static async Task<(SesionDelPortal? Sesion, Guid SucursalId, IResult? Rechazo)> UbicarAsync(
        string entidad, string permiso, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos,
        Func<IReadOnlyCollection<(Guid EmpresaId, Guid SucursalId)>, Task<Guid?>> buscar, CancellationToken ct)
    {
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

    private static async Task<IResult> PcsAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion, IReloj reloj, CancellationToken ct)
    {
        var alcance = await permisos.EnSucursalAsync(Sesion(actual), id, PermisoDePcs, ct);
        return alcance.Acceso switch
        {
            AccesoDelPortal.Permitido => RespuestasApi.Json(new { elementos = await new ConsultarPcsYOrdenes(operacion, reloj).PcsAsync(alcance.EmpresaId, id, ct) }),
            AccesoDelPortal.SinPermiso => SinPermiso(http),
            _ => RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Sucursal")),
        };
    }

    private static async Task<IResult> OrdenarAsync(
        Guid id, string tipo, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion, IReloj reloj,
        EmitirOrden emitir, CancellationToken ct)
    {
        var consulta = new ConsultarPcsYOrdenes(operacion, reloj);
        var (sesion, sucursalId, rechazo) = await UbicarAsync("PC", PermisoDePcs, http, actual, permisos, s => consulta.SucursalDePcAsync(s, id, ct), ct);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var resultado = await new OrdenarSobrePc(operacion, emitir, reloj).EjecutarAsync(sesion!, sucursalId, id, tipo, ct);
        return RespuestasApi.Respuesta(http, resultado, StatusCodes.Status202Accepted);
    }

    private static async Task<IResult> OrdenesAsync(
        HttpContext http, Guid? sucursalId, string? estado, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion, IReloj reloj,
        CancellationToken ct)
    {
        var filtroDeEstado = string.IsNullOrWhiteSpace(estado) ? null : estado.Trim();
        if (filtroDeEstado is not null && !ConsultarPcsYOrdenes.Estados.Contains(filtroDeEstado, StringComparer.Ordinal))
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.EstadoDeOrdenNoValido());
        }

        var visibles = await VisiblesAsync(Sesion(actual), permisos, PermisoDeOrdenes, ct);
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

        return RespuestasApi.Json(new { elementos = await new ConsultarPcsYOrdenes(operacion, reloj).OrdenesAsync(conPermiso, filtroDeEstado, ct) });
    }

    private static async Task<IResult> CancelarAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion, IReloj reloj, CancellationToken ct)
    {
        var consulta = new ConsultarPcsYOrdenes(operacion, reloj);
        var (sesion, sucursalId, rechazo) = await UbicarAsync("Orden", PermisoDeOrdenes, http, actual, permisos, s => consulta.SucursalDeOrdenAsync(s, id, ct), ct);
        return rechazo ?? RespuestasApi.Respuesta(http, await new CancelarOrden(operacion, reloj).EjecutarAsync(sesion!, sucursalId, id, ct));
    }
}
