using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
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
/// alcance: ajena, de otra organización o fuera del alcance responde 404 <c>core.no_existe</c>; visible sin el permiso, 403. Abrir y pedir cierre son de IT-679b.
/// </summary>
public static class RutasDeEmergenciaDelPortal
{
    private const string Permiso = PermisosDeSincronizacion.EmergenciaActivar;

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        grupo.MapGet("/emergencias", ListarAsync);
        grupo.MapGet("/emergencias/{id:guid}", DetalleAsync);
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
}
