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

internal sealed record PeticionDeCodigoDeEnlace(string? Modo);

/// <summary>
/// Rutas de SYN en el portal central (SPEC-SYN-003 §6 y §7.1; IT-614), bajo <c>/api/v1/portal</c>, con <c>syn.enlace.administrar</c>: código de enlace de una
/// sucursal, suspender y revocar su enlace. Solo las mapea el anfitrión central, en un grupo al que aplica el filtro de sesión del portal (D2: SYN no
/// referencia la API de CORE). La sucursal es un filtro que se cruza con el alcance de la sesión (<see cref="IPermisosDelPortal"/>): ajena, inexistente o sin
/// enlace responde 404 <c>core.no_existe</c>. Revocar pide repetir el segundo factor (§8.3).
/// </summary>
public static class RutasDelPortalDeSincronizacion
{
    private const string Permiso = PermisosDeSincronizacion.EnlaceAdministrar;
    private const int LimiteDeCuerpo = 1024;

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        var limite = new RequestSizeLimitAttribute(LimiteDeCuerpo);
        grupo.MapPost("/sucursales/{id:guid}/codigo-enlace", CodigoAsync).WithMetadata(limite);
        grupo.MapPost("/sucursales/{id:guid}/suspender-enlace", (Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ComandosSql sql,
            CambiarEstadoDelEnlace caso, CancellationToken ct) => CambiarAsync(id, http, actual, permisos, sql, (s, e) => caso.SuspenderAsync(s, e, ct), ct));
        grupo.MapPost("/sucursales/{id:guid}/revocar-enlace", (Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ComandosSql sql,
            CambiarEstadoDelEnlace caso, CancellationToken ct) => CambiarAsync(id, http, actual, permisos, sql, (s, e) => caso.RevocarAsync(s, e, ct), ct))
            .WithMetadata(ConfirmacionRecienteDelPortal.Instancia);
    }

    private static async Task<(SesionDelPortal? Sesion, IResult? Rechazo)> AlcanceAsync(
        Guid sucursalId, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, CancellationToken ct)
    {
        var sesion = actual.Sesion ?? throw new InvalidOperationException("Ruta del portal sin el filtro de sesión.");
        var alcance = await permisos.EnSucursalAsync(sesion, sucursalId, Permiso, ct);
        return alcance.Acceso switch
        {
            AccesoDelPortal.Permitido => (new SesionDelPortal(sesion.OrganizacionId, alcance.EmpresaId, sesion.UsuarioId), null),
            AccesoDelPortal.SinPermiso => (null, RespuestasApi.ErrorDeRegla(http, new ErrorRegla(RespuestasApi.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal."))),
            _ => (null, RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Sucursal"))),
        };
    }

    private static async Task<IResult> CodigoAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, GenerarCodigoDeEnlace caso, CancellationToken ct)
    {
        var (sesion, rechazo) = await AlcanceAsync(id, http, actual, permisos, ct);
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
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ComandosSql sql,
        Func<SesionDelPortal, Guid, Task<Resultado<EstadoDeEnlaceDto>>> cambio, CancellationToken ct)
    {
        var (sesion, rechazo) = await AlcanceAsync(id, http, actual, permisos, ct);
        if (rechazo is not null)
        {
            return rechazo;
        }

        // El enlace vigente de la sucursal, de la empresa del alcance (uno revocado ya no es vigente).
        if (await sql.EscalarAsync("SELECT id FROM syn_sucursal_enlace WHERE sucursal_vigente = @s AND empresa_id = @e", ct, ("@s", id), ("@e", sesion!.EmpresaId))
            is not Guid enlaceId)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Enlace"));
        }

        return RespuestasApi.Respuesta(http, await cambio(sesion, enlaceId));
    }
}
