using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Api;

/// <summary>Cuerpo de <c>POST /pcs/{id}/reasignar</c>: <c>cajaId</c> obligatorio, identificador o <c>null</c> (quitar la PC de su caja).</summary>
internal sealed record PeticionDeReasignacion(JsonElement CajaId);

/// <summary>
/// Caja de las PCs en el portal (SPEC-SYN-002 §10, SPEC-SYN-003 §6; IT-694, DEC-265), con <c>syn.dispositivo.administrar</c>: <c>GET /sucursales/{id}/cajas</c>
/// y <c>POST /pcs/{id}/reasignar {cajaId|null}</c> → 202 con la orden <c>reasignarPc</c> (política <see cref="PoliticaDeOrden.Reemplazar"/>, sin segundo
/// factor). Las cajas son de POS: se leen por <see cref="ICajasDelPortal"/>, nunca por sus tablas. Previa sobre la copia: PC <c>activa</c> (si no, 409
/// <c>syn.dispositivo.transicion_invalida</c>) y después las reglas de POS. La sucursal vuelve a comprobar todo al ejecutar. Alcance en <see cref="AlcanceDePcsDelPortal"/>.
/// </summary>
public static class RutasDeCajasDePcsDelPortal
{
    public const string TipoDeOrden = TiposDeOrden.ReasignarPc;

    private const string Permiso = PermisosDeSincronizacion.DispositivoAdministrar;
    private const int LimiteDeCuerpo = 1024;

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        grupo.MapGet("/sucursales/{id:guid}/cajas", CajasAsync);
        grupo.MapPost("/pcs/{id:guid}/reasignar", ReasignarAsync).WithMetadata(new RequestSizeLimitAttribute(LimiteDeCuerpo));
        RutasDeReasignacionDePcs.Mapear(grupo); // IT-858: reasignar de sucursal (DEC-338).
    }

    /// <summary>POS lo registra en el central (<c>CajaModulo.RegistrarParaElCentral</c>); sin él no se inventa una lista vacía.</summary>
    private static ICajasDelPortal Cajas(HttpContext http) =>
        http.RequestServices.GetService<ICajasDelPortal>() ?? throw new InvalidOperationException("POS no registró ICajasDelPortal en el central (IT-694).");

    private static async Task<IResult> CajasAsync(Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, CancellationToken ct)
    {
        var alcance = await permisos.EnSucursalAsync(AlcanceDePcsDelPortal.Sesion(actual), id, Permiso, ct);
        return alcance.Acceso switch
        {
            AccesoDelPortal.Permitido => RespuestasApi.Json(new { elementos = await Cajas(http).ListarAsync(alcance.EmpresaId, id, ct) }),
            AccesoDelPortal.SinPermiso => AlcanceDePcsDelPortal.SinPermiso(http),
            _ => RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Sucursal")),
        };
    }

    private static async Task<IResult> ReasignarAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion, IReloj reloj, EmitirOrden emitir,
        CancellationToken ct)
    {
        var consulta = new ConsultarPcsYOrdenes(operacion, reloj);
        var (sesion, sucursalId, rechazo) = await AlcanceDePcsDelPortal.UbicarAsync(
            "PC", Permiso, http, actual, permisos, s => consulta.SucursalDePcAsync(s, id, ct), ct);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var peticion = await RespuestasApi.LeerAsync<PeticionDeReasignacion>(http, ct);
        Guid? cajaId = null;
        if (peticion is null || peticion.CajaId.ValueKind is not (JsonValueKind.Null or JsonValueKind.String))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        if (peticion.CajaId.ValueKind == JsonValueKind.String)
        {
            if (!peticion.CajaId.TryGetGuid(out var caja))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            cajaId = caja;
        }

        var cajas = Cajas(http);
        var empresaId = sesion!.EmpresaId;
        async Task<ErrorRegla?> ComprobarAsync(PcDeLaCopia pc, CancellationToken c)
        {
            if (pc.Estado != "activa")
            {
                return ErroresSincronizacion.TransicionInvalida("reasignar", pc.Estado);
            }

            var reglas = await cajas.ComprobarReasignacionAsync(empresaId, pc.SucursalId, pc.Id, cajaId, c);
            return reglas.EsCorrecto ? null : reglas.Error;
        }

        var resultado = await new OrdenarSobrePc(operacion, emitir, reloj).EjecutarAsync(
            sesion, sucursalId, new PeticionDeOrdenSobrePc(id, TipoDeOrden, PoliticaDeOrden.Reemplazar, new { dispositivoId = id, cajaId }, ComprobarAsync), ct);
        return AlcanceDePcsDelPortal.Respuesta(http, resultado, StatusCodes.Status202Accepted);
    }
}
