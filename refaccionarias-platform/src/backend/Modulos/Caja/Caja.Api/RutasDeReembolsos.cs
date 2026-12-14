using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Caja.Aplicacion;
using Plataforma.Caja.Contratos;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Caja.Api;

/// <summary>
/// <c>POST /pos/reembolsos</c> (SPEC-POS-001 §5.1, SPEC-VEN-003 §5.1). Exige <c>pos.cobro.registrar</c> y, según el tipo, <c>ven.venta.cancelar</c>, <c>ven.devolucion.registrar</c>, <c>ven.anticipo.recibir</c> o
/// <c>fin.abono.registrar</c>; las autorizaciones de la operación las piden VEN o FIN. Es dueña de la transacción: ante un interbloqueo o una carrera con el gemelo repite todo, sin SAVEPOINT.
/// </summary>
internal static class RutasDeReembolsos
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 4);
        grupo.MapGet("/reembolsos/pagos-reembolsables", PagosReembolsablesAsync).ConPermiso(PermisosDeCaja.CobroRegistrar);
        grupo.MapPost("/reembolsos", ReembolsarAsync).ConPermiso(PermisosDeCaja.CobroRegistrar).SuspendibleEnEmergencia().Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> PagosReembolsablesAsync(HttpContext http, IContextoOperacion c, ConsultarPagosReembolsables caso, CancellationToken ct)
    {
        if (!ParametrosDeConsulta.TryGuid(http, "documentoId", out var documento))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasCaja.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, ParametrosDeConsulta.Texto(http, "documentoTipo"), documento, ct));
    }

    private static async Task<IResult> ReembolsarAsync(HttpContext http, IContextoOperacion c, IPermisos permisos, IConexionOperacion operacion, Reembolsar caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<ReembolsoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var permiso = peticion.Tipo switch
        {
            Reembolsar.TipoCancelacion => PermisosDeVentas.VentaCancelar,
            Reembolsar.TipoDevolucion => PermisosDeVentas.DevolucionRegistrar,
            Reembolsar.TipoAnticipo => PermisosDeVentas.AnticipoRecibir,
            Reembolsar.TipoAbono => CobrarAbonos.PermisoDeAbonar,
            _ => null,
        };
        if (permiso is not null && !await permisos.TieneAsync(permiso, ct))
        {
            return RespuestasApi.Error(http, StatusCodes.Status403Forbidden, RespuestasApi.TipoAcceso, Caja.Dominio.ErroresCaja.PermisoDenegado());
        }

        var r = await ReintentoDeOperacion.EjecutarAsync(operacion, "pos.reembolso", (_, ct2) => caso.ReembolsarAsync(c.SesionRequerida, peticion, ct2), null, ct);
        return RespuestasCaja.Creado(http, r, r.EsCorrecto ? $"/api/v1/pos/pagos/{r.Valor.Reembolsos[0].PagoId}" : string.Empty);
    }
}
