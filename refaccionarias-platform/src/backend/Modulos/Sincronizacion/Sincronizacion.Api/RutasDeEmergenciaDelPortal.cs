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
/// Emergencias en el portal central (propuesta de enmienda a SPEC-SYN-005 §5 bis; IT-679a), bajo <c>/api/v1/portal</c> y con la sesión completa: solo
/// consultas, sin segundo factor reciente. El único permiso es <c>syn.emergencia.activar</c> (duda N6 abierta: <c>syn.estado.consultar</c> no basta ni
/// amplía). La lista recorre <c>sucursalesPermitidas</c> de la sesión y deja las que tienen el permiso; el detalle cruza la sucursal de la emergencia con el
/// alcance: ajena, de otra organización o fuera del alcance responde 404 <c>core.no_existe</c>; visible sin el permiso, 403. Abrir
/// (<c>POST /sucursales/{id}/emergencia</c> → 201) y pedir cierre (<c>POST /emergencias/{id}/cerrar</c> → 202) son de IT-679b: mismo permiso y mismo
/// cruce con el alcance, y además repiten el segundo factor (403 <c>portal.sesion.confirmar</c>). La empresa y la sucursal nunca salen del cuerpo.
/// </summary>
public static class RutasDeEmergenciaDelPortal
{
    private const string Permiso = PermisosDeSincronizacion.EmergenciaActivar;
    private const int LimiteDeCuerpo = 4 * 1024;

    private sealed record PeticionConMotivo(string? Motivo);

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        grupo.MapGet("/emergencias", ListarAsync);
        grupo.MapGet("/emergencias/{id:guid}", DetalleAsync);
        grupo.MapPost("/sucursales/{id:guid}/emergencia", AbrirAsync)
            .WithMetadata(new RequestSizeLimitAttribute(LimiteDeCuerpo)).WithMetadata(ConfirmacionRecienteDelPortal.Instancia);
        grupo.MapPost("/emergencias/{id:guid}/cerrar", CerrarAsync)
            .WithMetadata(new RequestSizeLimitAttribute(LimiteDeCuerpo)).WithMetadata(ConfirmacionRecienteDelPortal.Instancia);
    }

    private static SesionDePortal Sesion(ISesionDePortalActual actual) =>
        actual.Sesion ?? throw new InvalidOperationException("Ruta del portal sin el filtro de sesión.");

    /// <summary>Una fila por sucursal enlazada del alcance con el permiso (las demás no se listan), ordenadas por identificador.</summary>
    private static async Task<IResult> ListarAsync(ISesionDePortalActual actual, IPermisosDelPortal permisos, ConsultarEmergencias caso, CancellationToken ct)
    {
        var sesion = Sesion(actual);
        var visibles = new Dictionary<Guid, (Guid EmpresaId, string Nombre)>();
        foreach (var sucursalId in sesion.SucursalesPermitidas.Distinct())
        {
            var alcance = await permisos.EnSucursalAsync(sesion, sucursalId, Permiso, ct);
            if (alcance.Acceso == AccesoDelPortal.Permitido)
            {
                visibles[sucursalId] = (alcance.EmpresaId, alcance.NombreDeSucursal!);
            }
        }

        var filas = await caso.DeSucursalesAsync(sesion.OrganizacionId, [.. visibles.Select(v => (v.Value.EmpresaId, v.Key))], ct);
        return RespuestasApi.Json(new
        {
            elementos = filas.Select(f => new
            {
                sucursalId = f.Estado.SucursalId,
                nombre = visibles[f.Estado.SucursalId].Nombre,
                estado = f.Estado.Estado,
                emergenciaId = f.Estado.EmergenciaId,
                epoca = f.Estado.Epoca,
                abiertaEn = f.Estado.AbiertaEn,
                ultimoLatidoEn = f.Estado.UltimoLatidoEn,
                ordenSuspender = f.EstadoDeLaOrden is null ? null : new { estado = f.EstadoDeLaOrden, entregadaEn = f.OrdenEntregadaEn },
            }),
        });
    }

    private static async Task<IResult> DetalleAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ConsultarEmergencias caso, CancellationToken ct)
    {
        var sesion = Sesion(actual);
        var noExiste = RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Emergencia"));
        if (await caso.SucursalDeAsync(sesion.OrganizacionId, id, ct) is not { } sucursalId)
        {
            return noExiste;
        }

        var alcance = await permisos.EnSucursalAsync(sesion, sucursalId, Permiso, ct);
        if (alcance.Acceso == AccesoDelPortal.SinPermiso)
        {
            return RespuestasApi.ErrorDeRegla(http, new ErrorRegla(RespuestasApi.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal."));
        }

        if (alcance.Acceso != AccesoDelPortal.Permitido)
        {
            return noExiste;
        }

        var resultado = await caso.DetalleAsync(new SesionDelPortal(sesion.OrganizacionId, alcance.EmpresaId, sesion.UsuarioId), sucursalId, id, ct);
        if (!resultado.EsCorrecto)
        {
            return RespuestasApi.ErrorDeRegla(http, resultado.Error!);
        }

        var d = resultado.Valor;
        var m = d.Emergencia;
        return RespuestasApi.Json(new
        {
            id = m.Id,
            sucursalId = m.SucursalId,
            nombre = alcance.NombreDeSucursal,
            estado = m.Estado,
            epoca = m.Epoca,
            motivo = m.Motivo,
            abiertaPor = m.AbiertaPor,
            abiertaEn = m.AbiertaEn,
            ultimoLatidoVisto = m.UltimoLatidoVisto,
            cerradaPor = d.CerradaPor,
            cerradaEn = m.CerradaEn,
            resultadoVerificacion = d.ResultadoVerificacion,
            ordenSuspender = new { id = m.OrdenId, estado = d.EstadoDeLaOrden, entregadaEn = d.OrdenEntregadaEn },
            pasos = Array.Empty<object>(),
        });
    }

    private static IResult SinPermiso(HttpContext http) =>
        RespuestasApi.ErrorDeRegla(http, new ErrorRegla(RespuestasApi.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal."));

    /// <summary>Abre la emergencia de la sucursal de la ruta, cruzada con el alcance; la empresa sale del alcance (IT-679b; CP-SYN-120 a CP-SYN-122).</summary>
    private static async Task<IResult> AbrirAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, AbrirEmergencia caso, CancellationToken ct)
    {
        var sesion = Sesion(actual);
        var alcance = await permisos.EnSucursalAsync(sesion, id, Permiso, ct);
        if (alcance.Acceso == AccesoDelPortal.SinPermiso)
        {
            return SinPermiso(http);
        }

        if (alcance.Acceso != AccesoDelPortal.Permitido)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Sucursal"));
        }

        var peticion = await RutasComunes.LeerAsync<PeticionConMotivo>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var resultado = await caso.EjecutarAsync(new SesionDelPortal(sesion.OrganizacionId, alcance.EmpresaId, sesion.UsuarioId), id, peticion.Motivo, ct);
        if (!resultado.EsCorrecto)
        {
            // SPEC-SYN-005 §5: «activa» y «sucursal_en_linea» son 409; RespuestasApi los mandaría a 422 por su sufijo (Compartido, fuera de la reserva).
            return resultado.Error!.Codigo is ErroresSincronizacion.CodigoEmergenciaActiva or ErroresSincronizacion.CodigoEmergenciaSucursalEnLinea
                ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, resultado.Error)
                : RespuestasApi.ErrorDeRegla(http, resultado.Error!);
        }

        var m = resultado.Valor;
        return RespuestasApi.Creado($"/api/v1/portal/emergencias/{m.Id}", new
        {
            id = m.Id,
            sucursalId = m.SucursalId,
            estado = m.Estado,
            epoca = m.Epoca,
            motivo = m.Motivo,
            abiertaPor = m.AbiertaPor,
            abiertaEn = m.AbiertaEn,
            ultimoLatidoVisto = m.UltimoLatidoVisto,
            ordenSuspender = new { id = m.OrdenId },
        });
    }

    /// <summary>
    /// Pide el cierre: la sucursal de la emergencia se cruza con el alcance (ajena, 404; visible sin el permiso, 403). Responde 202 también si ya estaba en
    /// <c>conciliando</c> (IT-679b; CP-SYN-124 y CP-SYN-126). El cuerpo es opcional.
    /// </summary>
    private static async Task<IResult> CerrarAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, ConsultarEmergencias consulta, IConexionOperacion operacion,
        IReloj reloj, CancellationToken ct)
    {
        var sesion = Sesion(actual);
        var noExiste = RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Emergencia"));
        if (await consulta.SucursalDeAsync(sesion.OrganizacionId, id, ct) is not { } sucursalId)
        {
            return noExiste;
        }

        var alcance = await permisos.EnSucursalAsync(sesion, sucursalId, Permiso, ct);
        if (alcance.Acceso == AccesoDelPortal.SinPermiso)
        {
            return SinPermiso(http);
        }

        if (alcance.Acceso != AccesoDelPortal.Permitido)
        {
            return noExiste;
        }

        string? motivo = null;
        if (http.Request.ContentLength is > 0 || http.Request.HasJsonContentType())
        {
            var peticion = await RutasComunes.LeerAsync<PeticionConMotivo>(http, ct);
            if (peticion is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            motivo = peticion.Motivo;
        }

        var resultado = await new PedirCierreDeEmergencia(operacion, reloj).EjecutarAsync(
            new SesionDelPortal(sesion.OrganizacionId, alcance.EmpresaId, sesion.UsuarioId), sucursalId, id, motivo, ct);
        if (!resultado.EsCorrecto)
        {
            return RespuestasApi.ErrorDeRegla(http, resultado.Error!);
        }

        var c = resultado.Valor;
        return RespuestasApi.Json(new { id = c.Id, sucursalId = c.SucursalId, estado = c.Estado, cerradaPor = c.CerradaPor }, StatusCodes.Status202Accepted);
    }
}
