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

internal sealed record PeticionDeCodigoDeEnlace(string? Modo);

/// <summary>
/// Rutas de SYN en el portal central (SPEC-SYN-003 §6, §7.1 y §7.5; IT-614 e IT-623), bajo <c>/api/v1/portal</c>: con <c>syn.enlace.administrar</c>, código de
/// enlace de una sucursal, suspender y revocar su enlace; con <c>syn.estado.consultar</c>, el estado de las sucursales. Solo las mapea el anfitrión central, en un grupo al que aplica el filtro de sesión del portal (D2: SYN no
/// referencia la API de CORE). La sucursal es un filtro que se cruza con el alcance de la sesión (<see cref="IPermisosDelPortal"/>): ajena, inexistente o sin
/// enlace responde 404 <c>core.no_existe</c>. Revocar pide repetir el segundo factor (§8.3).
/// </summary>
public static class RutasDelPortalDeSincronizacion
{
    private const string Permiso = PermisosDeSincronizacion.EnlaceAdministrar;
    private const string PermisoDeEstado = PermisosDeSincronizacion.EstadoConsultar;
    private const int LimiteDeCuerpo = 1024;

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        var limite = new RequestSizeLimitAttribute(LimiteDeCuerpo);
        grupo.MapPost("/sucursales/{id:guid}/codigo-enlace", CodigoAsync).WithMetadata(limite);
        grupo.MapPost("/sucursales/{id:guid}/suspender-enlace", (Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos,
            CambiarEstadoDelEnlace caso, CancellationToken ct) => CambiarAsync(id, http, actual, permisos, (s, e) => caso.SuspenderDeSucursalAsync(s, e, ct), ct)).WithMetadata(limite);
        grupo.MapPost("/sucursales/{id:guid}/revocar-enlace", (Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos,
            CambiarEstadoDelEnlace caso, CancellationToken ct) => CambiarAsync(id, http, actual, permisos, (s, e) => caso.RevocarDeSucursalAsync(s, e, ct), ct))
            .WithMetadata(limite).WithMetadata(ConfirmacionRecienteDelPortal.Instancia);
        grupo.MapGet("/sucursales/estado", EstadosAsync);
        grupo.MapGet("/sucursales/{id:guid}/estado", EstadoAsync);
        RutasDeRevisionDelPortal.Mapear(grupo);
        RutasDePcsYOrdenesDelPortal.Mapear(grupo);
        RutasDeCajasDePcsDelPortal.Mapear(grupo); // IT-694.
        RutasDeHistorialDePcDelPortal.Mapear(grupo); // IT-695.
        RutasDeAltaDePcDelPortal.Mapear(grupo);
        RutasDeRenombrarPcDelPortal.Mapear(grupo);
        RutasDeEmergenciaDelPortal.Mapear(grupo);
        RutasDeVersionesDelPortal.Mapear(grupo);
    }

    private static async Task<(SesionDelPortal? Sesion, string? NombreDeSucursal, IResult? Rechazo)> AlcanceAsync(
        Guid sucursalId, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, CancellationToken ct, string permiso = Permiso)
    {
        var sesion = actual.Sesion ?? throw new InvalidOperationException("Ruta del portal sin el filtro de sesión.");
        var alcance = await permisos.EnSucursalAsync(sesion, sucursalId, permiso, ct);
        return alcance.Acceso switch
        {
            AccesoDelPortal.Permitido => (new SesionDelPortal(sesion.OrganizacionId, alcance.EmpresaId, sesion.UsuarioId), alcance.NombreDeSucursal, null),
            AccesoDelPortal.SinPermiso => (null, null, RespuestasApi.ErrorDeRegla(http, new ErrorRegla(RespuestasApi.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal."))),
            _ => (null, null, RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Sucursal"))),
        };
    }

    private static async Task<IResult> CodigoAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, GenerarCodigoDeEnlace caso, CancellationToken ct)
    {
        var (sesion, _, rechazo) = await AlcanceAsync(id, http, actual, permisos, ct);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var peticion = await RespuestasApi.LeerAsync<PeticionDeCodigoDeEnlace>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await caso.EjecutarAsync(sesion!, id, peticion.Modo, ct);
        return resultado.EsCorrecto
            ? RespuestasApi.Json(new { enlaceId = resultado.Valor.EnlaceId, codigo = resultado.Valor.Codigo, modo = resultado.Valor.Modo, venceEn = resultado.Valor.VenceEn })
            : RespuestasApi.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> CambiarAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos,
        Func<SesionDelPortal, Guid, Task<Resultado<EstadoDeEnlaceDto>>> cambio, CancellationToken ct)
    {
        var (sesion, _, rechazo) = await AlcanceAsync(id, http, actual, permisos, ct);
        return rechazo ?? RespuestasApi.Respuesta(http, await cambio(sesion!, id));
    }

    /// <summary>El estado de una sucursal del alcance (§7.5). Ajena o inexistente: 404; visible sin el permiso: 403.</summary>
    private static async Task<IResult> EstadoAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ConsultarEstadoDeSucursales caso, CancellationToken ct)
    {
        var (sesion, nombre, rechazo) = await AlcanceAsync(id, http, actual, permisos, ct, PermisoDeEstado);
        return rechazo ?? RespuestasApi.Json((await caso.EjecutarAsync([(sesion!.EmpresaId, id, nombre!)], ct))[0]);
    }

    /// <summary>El estado de las sucursales del alcance de la sesión con el permiso (las demás no se listan), ordenadas por identificador.</summary>
    private static async Task<IResult> EstadosAsync(
        HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ConsultarEstadoDeSucursales caso, CancellationToken ct)
    {
        var sesion = actual.Sesion ?? throw new InvalidOperationException("Ruta del portal sin el filtro de sesión.");
        var visibles = new List<(Guid EmpresaId, Guid SucursalId, string Nombre)>();
        foreach (var sucursalId in sesion.SucursalesPermitidas.Distinct().Order())
        {
            var alcance = await permisos.EnSucursalAsync(sesion, sucursalId, PermisoDeEstado, ct);
            if (alcance.Acceso == AccesoDelPortal.Permitido)
            {
                visibles.Add((alcance.EmpresaId, sucursalId, alcance.NombreDeSucursal!));
            }
        }

        return RespuestasApi.Json(new { elementos = await caso.EjecutarAsync(visibles, ct) });
    }
}
