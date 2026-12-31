using System.Text.Json;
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

/// <summary>Cuerpo de <c>POST /pcs/{id}/reasignar-sucursal</c>: <c>sucursalDestinoId</c> y <c>motivo</c>, los dos obligatorios.</summary>
internal sealed record PeticionDeReasignacionDeSucursal(JsonElement SucursalDestinoId, JsonElement Motivo);

/// <summary>
/// Reasignar un equipo de sucursal desde el portal (SPEC-SYN-001 §6.6; IT-858, DEC-338): <c>POST /pcs/{id}/reasignar-sucursal { sucursalDestinoId, motivo }</c>
/// con <c>syn.dispositivo.administrar</c> en las dos sucursales → 202 con la orden <c>moverPc</c>. PC o destino fuera del alcance: el mismo 404
/// <c>core.no_existe</c>. Las reglas están en <see cref="ReasignarPcDeSucursal"/>; <c>syn.pc.reasignacion.sucursal_no_al_corriente</c> responde 409.
/// </summary>
public static class RutasDeReasignacionDePcs
{
    private const string Permiso = PermisosDeSincronizacion.DispositivoAdministrar;
    private const int LimiteDeCuerpo = 1024;
    private const string EncabezadoDeClave = "Idempotency-Key";

    public static void Mapear(RouteGroupBuilder grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        grupo.MapPost("/pcs/{id:guid}/reasignar-sucursal", ReasignarAsync).WithMetadata(new RequestSizeLimitAttribute(LimiteDeCuerpo));
    }

    private static async Task<IResult> ReasignarAsync(
        Guid id, HttpContext http, ISesionDePortalActual actual, IPermisosDelPortal permisos, IConexionOperacion operacion, IReloj reloj, EmitirOrden emitir,
        NombresDePc nombres, ILicencias licencias, CancellationToken ct)
    {
        var consulta = new ConsultarPcsYOrdenes(operacion, reloj);
        var (sesion, sucursalId, rechazo) = await AlcanceDePcsDelPortal.UbicarAsync(
            "PC", Permiso, http, actual, permisos, s => consulta.SucursalDePcAsync(s, id, ct), ct);
        if (rechazo is not null)
        {
            return rechazo;
        }

        var peticion = await RespuestasApi.LeerAsync<PeticionDeReasignacionDeSucursal>(http, ct);
        if (peticion is null || peticion.SucursalDestinoId.ValueKind != JsonValueKind.String || !peticion.SucursalDestinoId.TryGetGuid(out var destinoId)
            || peticion.Motivo.ValueKind is not (JsonValueKind.String or JsonValueKind.Null or JsonValueKind.Undefined))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        // El destino, con el mismo permiso y en la misma empresa; fuera del alcance responde igual que una sucursal que no existe (sin enumerar).
        var alcance = await permisos.EnSucursalAsync(AlcanceDePcsDelPortal.Sesion(actual), destinoId, Permiso, ct);
        if (alcance.Acceso != AccesoDelPortal.Permitido || alcance.EmpresaId != sesion!.EmpresaId)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.NoExiste("Sucursal"));
        }

        // El central no tiene el filtro de idempotencia de la sucursal: la clave (opcional, UUID) viaja a la orden y ahí se compara (m4, opción b).
        Guid? clave = null;
        var encabezado = http.Request.Headers[EncabezadoDeClave].ToString();
        if (encabezado.Length > 0)
        {
            if (!Guid.TryParse(encabezado, out var leida) || leida == Guid.Empty)
            {
                return RespuestasApi.ErrorDeRegla(http, ErroresSincronizacion.DatosInvalidos([new DetalleError(EncabezadoDeClave, "La clave de idempotencia es un UUID.")]));
            }

            clave = leida;
        }

        var motivo = peticion.Motivo.ValueKind == JsonValueKind.String ? peticion.Motivo.GetString() : null;
        var resultado = await new ReasignarPcDeSucursal(operacion, emitir, reloj, nombres, licencias).EjecutarAsync(sesion, sucursalId, id, destinoId, motivo, clave, ct);
        return resultado is { EsCorrecto: false, Error.Codigo: ErroresSincronizacion.CodigoReasignacionNoAlCorriente }
            ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, resultado.Error)
            : AlcanceDePcsDelPortal.Respuesta(http, resultado, StatusCodes.Status202Accepted);
    }
}
