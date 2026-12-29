using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Core.Api.Portal;
using Plataforma.Core.Aplicacion.Emergencia;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Api.Emergencia;

internal sealed record PeticionDeCredencialDeEmergencia(string? Contrasena);

/// <summary>
/// Credenciales de emergencia de una sucursal en el portal central (propuesta de enmienda a SPEC-SYN-005 §5 bis, US-SYN-024; IT-679a), bajo
/// <c>/api/v1/portal/sucursales/{id}/credenciales-emergencia</c> y con la sesión completa; permiso <c>syn.emergencia.activar</c> en la sucursal. La
/// sucursal de la ruta se cruza con el alcance de la sesión y la empresa sale del alcance, nunca del cuerpo: ajena, de otra organización o fuera del
/// alcance, 404 <c>core.no_existe</c>; visible sin el permiso, 403. Dar de alta o cambiar pide repetir el segundo factor (403 <c>portal.sesion.confirmar</c>);
/// la baja no (protege) y cierra la sesión de emergencia abierta. El resumen de la credencial nunca sale. Solo la mapea el anfitrión central.
/// </summary>
public static class RutasDeCredencialDeEmergenciaDelPortal
{
    private const int LimiteDeCuerpo = 4 * 1024;
    private const int LimiteDeBorrado = 1024;

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        grupo.MapGet("/sucursales/{id:guid}/credenciales-emergencia", ListarAsync);
        grupo.MapPut("/sucursales/{id:guid}/credenciales-emergencia/{usuarioId:guid}", AltaAsync)
            .WithMetadata(new RequestSizeLimitAttribute(LimiteDeCuerpo))
            .WithMetadata(ConfirmacionRecienteDelPortal.Instancia);
        grupo.MapDelete("/sucursales/{id:guid}/credenciales-emergencia/{usuarioId:guid}", BajaAsync)
            .WithMetadata(new RequestSizeLimitAttribute(LimiteDeBorrado));
    }

    /// <summary>La sesión con la empresa de la sucursal ya cruzada con el alcance, o la respuesta de rechazo.</summary>
    private static async Task<(SesionDePortal? Sesion, IResult? Rechazo)> AlcanceAsync(
        Guid sucursalId, HttpContext http, IPermisosDelPortal permisos, CancellationToken cancelacion)
    {
        var sesion = http.SesionDePortal() ?? throw new InvalidOperationException("Ruta del portal sin el filtro de sesión.");
        var alcance = await permisos.EnSucursalAsync(sesion, sucursalId, ReglasDeEmergencia.PermisoActivar, cancelacion);
        var rechazo = RutasDeEmpresasDelPortal.Rechazo(http, alcance, "Sucursal");
        return rechazo is null ? (sesion with { EmpresaId = alcance.EmpresaId }, null) : (null, rechazo);
    }

    private static object Vista(CredencialDeEmergenciaDto c) => new { usuarioId = c.UsuarioId, sucursalId = c.SucursalId, estado = c.Estado, version = c.Version };

    private static async Task<IResult> ListarAsync(
        Guid id, HttpContext http, IPermisosDelPortal permisos, AdministrarCredencialDeEmergencia caso, CancellationToken cancelacion)
    {
        var (sesion, rechazo) = await AlcanceAsync(id, http, permisos, cancelacion);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var resultado = await caso.ListarAsync(sesion!, id, cancelacion);
        return resultado.EsCorrecto
            ? RutasComunes.Json(new
            {
                elementos = resultado.Valor.Select(c => new
                {
                    usuarioId = c.UsuarioId,
                    nombreAcceso = c.NombreAcceso,
                    estado = c.Estado,
                    altaEn = c.AltaEn,
                    altaPor = c.AltaPor,
                    actualizadaEn = c.ActualizadaEn,
                    actualizadaPor = c.ActualizadaPor,
                }),
            })
            : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> AltaAsync(
        Guid id, Guid usuarioId, HttpContext http, IPermisosDelPortal permisos, AdministrarCredencialDeEmergencia caso, CancellationToken cancelacion)
    {
        var (sesion, rechazo) = await AlcanceAsync(id, http, permisos, cancelacion);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var peticion = await RutasComunes.LeerAsync<PeticionDeCredencialDeEmergencia>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.DarDeAltaAsync(sesion!, id, usuarioId, peticion.Contrasena, cancelacion);
        return resultado.EsCorrecto ? RutasComunes.Json(Vista(resultado.Valor)) : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    /// <summary>La credencial debe estar dada de alta en la sucursal de la ruta (otra: 404); la baja repetida responde 200 sin cambio.</summary>
    private static async Task<IResult> BajaAsync(
        Guid id, Guid usuarioId, HttpContext http, IPermisosDelPortal permisos, AdministrarCredencialDeEmergencia caso, CancellationToken cancelacion)
    {
        var (sesion, rechazo) = await AlcanceAsync(id, http, permisos, cancelacion);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var deLaSucursal = await caso.ListarAsync(sesion!, id, cancelacion);
        if (!deLaSucursal.EsCorrecto)
        {
            return RutasComunes.ErrorDeRegla(http, deLaSucursal.Error!);
        }

        if (!deLaSucursal.Valor.Any(c => c.UsuarioId == usuarioId))
        {
            return RutasComunes.ErrorDeRegla(http, ErroresCore.NoExiste("Credencial"));
        }

        var resultado = await caso.DarDeBajaAsync(sesion!, usuarioId, cancelacion);
        return resultado.EsCorrecto ? RutasComunes.Json(Vista(resultado.Valor)) : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }
}
