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
/// PCs y órdenes en el portal central (SPEC-SYN-003 §6, filas PCs y Órdenes; SPEC-SYN-002 §10; IT-656, IT-691). PCs con <c>syn.dispositivo.administrar</c>:
/// <c>GET /sucursales/{id}/pcs</c> y <c>POST /pcs/{id}/suspender|revocar|reactivar</c> → 202 con la orden (revocar y reactivar repiten el segundo
/// factor: D3, DEC-280). Órdenes con <c>syn.enlace.administrar</c>: <c>GET /ordenes?sucursalId&amp;estado</c> (cuerpo solo con los campos visibles) y
/// <c>DELETE /ordenes/{id}</c>. Alcance en <see cref="AlcanceDePcsDelPortal"/>. Los casos de uso se arman aquí con sus dependencias (no piden registro propio).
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
            IReloj reloj, EmitirOrden emitir, CancellationToken ct) =>
            OrdenarAsync(new PeticionDeOrdenSobrePc(id, TiposDeOrden.SuspenderPc, PoliticaDeOrden.Reutilizar), http, actual, permisos, operacion, reloj, emitir, ct))
            .WithMetadata(limite);
        grupo.MapPost("/pcs/{id:guid}/revocar", (Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion,
            IReloj reloj, EmitirOrden emitir, CancellationToken ct) =>
            OrdenarAsync(new PeticionDeOrdenSobrePc(id, TiposDeOrden.RevocarPc, PoliticaDeOrden.Reutilizar), http, actual, permisos, operacion, reloj, emitir, ct))
            .WithMetadata(limite).WithMetadata(ConfirmacionRecienteDelPortal.Instancia);

        // IT-691 (DEC-280): solo una PC suspendida en la copia; la sucursal comprueba otra vez y pide la licencia.
        grupo.MapPost("/pcs/{id:guid}/reactivar", (Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion,
            IReloj reloj, EmitirOrden emitir, CancellationToken ct) =>
            OrdenarAsync(new PeticionDeOrdenSobrePc(id, TiposDeOrden.ReactivarPc, PoliticaDeOrden.Reutilizar, Comprobar: SoloSuspendida), http, actual, permisos, operacion, reloj, emitir, ct))
            .WithMetadata(limite).WithMetadata(ConfirmacionRecienteDelPortal.Instancia);
        grupo.MapGet("/ordenes", OrdenesAsync);
        grupo.MapDelete("/ordenes/{id:guid}", CancelarAsync).WithMetadata(limite);
    }

    private static Task<ErrorRegla?> SoloSuspendida(PcDeLaCopia pc, CancellationToken ct) =>
        Task.FromResult(pc.Estado == "suspendida" ? null : ErroresSincronizacion.TransicionInvalida("reactivar", pc.Estado));

    private static async Task<IResult> PcsAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion, IReloj reloj, CancellationToken ct)
    {
        var alcance = await permisos.EnSucursalAsync(AlcanceDePcsDelPortal.Sesion(actual), id, PermisoDePcs, ct);
        return alcance.Acceso switch
        {
            AccesoDelPortal.Permitido => RespuestasApi.Json(new { elementos = await new ConsultarPcsYOrdenes(operacion, reloj).PcsAsync(alcance.EmpresaId, id, ct) }),
            AccesoDelPortal.SinPermiso => AlcanceDePcsDelPortal.SinPermiso(http),
            _ => RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Sucursal")),
        };
    }

    private static async Task<IResult> OrdenarAsync(
        PeticionDeOrdenSobrePc peticion, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion, IReloj reloj,
        EmitirOrden emitir, CancellationToken ct)
    {
        var consulta = new ConsultarPcsYOrdenes(operacion, reloj);
        var (sesion, sucursalId, rechazo) = await AlcanceDePcsDelPortal.UbicarAsync(
            "PC", PermisoDePcs, http, actual, permisos, s => consulta.SucursalDePcAsync(s, peticion.PcId, ct), ct);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var resultado = await new OrdenarSobrePc(operacion, emitir, reloj).EjecutarAsync(sesion!, sucursalId, peticion, ct);
        return AlcanceDePcsDelPortal.Respuesta(http, resultado, StatusCodes.Status202Accepted);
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

        var visibles = await AlcanceDePcsDelPortal.VisiblesAsync(AlcanceDePcsDelPortal.Sesion(actual), permisos, PermisoDeOrdenes, ct);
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
            return AlcanceDePcsDelPortal.SinPermiso(http);
        }

        return RespuestasApi.Json(new { elementos = await new ConsultarPcsYOrdenes(operacion, reloj).OrdenesAsync(conPermiso, filtroDeEstado, ct) });
    }

    private static async Task<IResult> CancelarAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion, IReloj reloj, CancellationToken ct)
    {
        var consulta = new ConsultarPcsYOrdenes(operacion, reloj);
        var (sesion, sucursalId, rechazo) = await AlcanceDePcsDelPortal.UbicarAsync(
            "Orden", PermisoDeOrdenes, http, actual, permisos, s => consulta.SucursalDeOrdenAsync(s, id, ct), ct);
        return rechazo ?? RespuestasApi.Respuesta(http, await new CancelarOrden(operacion, reloj).EjecutarAsync(sesion!, sucursalId, id, ct));
    }
}
