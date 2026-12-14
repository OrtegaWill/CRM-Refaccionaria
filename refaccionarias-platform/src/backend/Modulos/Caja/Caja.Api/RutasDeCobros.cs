using System.Globalization;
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
/// La venta con cobro, el cobro de documentos, la consulta de un pago, los pendientes de cobro y el comprobante (SPEC-POS-001 §5.1). Leen, llaman al caso de uso y responden;
/// sin reglas. Ninguna ruta acepta empresa, sucursal, turno ni cajero: salen de la sesión. Cobrar exige <c>pos.cobro.registrar</c>; vender, además, <c>ven.venta.crear</c>.
/// </summary>
internal static class RutasDeCobros
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 4);
        grupo.MapPost("/ventas", VenderAsync).ConPermiso(PermisosDeCaja.CobroRegistrar).SuspendibleEnEmergencia().Idempotente().WithMetadata(limite);
        grupo.MapPost("/cobros", CobrarAsync).ConPermiso(PermisosDeCaja.CobroRegistrar).SuspendibleEnEmergencia().Idempotente().WithMetadata(limite);
        grupo.MapGet("/pagos/{pagoId:guid}", ObtenerPagoAsync).ConPermiso(PermisosDeCaja.CobroRegistrar).LecturaHistorica();
        grupo.MapGet("/pendientes-cobro", PendientesAsync).ConPermiso(PermisosDeCaja.CobroRegistrar);
        grupo.MapGet("/comprobantes/{documentoId:guid}", ComprobanteAsync).ConPermiso(PermisosDeCaja.CobroRegistrar).LecturaHistorica();
    }

    private static async Task<IResult> VenderAsync(HttpContext http, IContextoOperacion c, IPermisos permisos, IConexionOperacion operacion, CobrarVentas caso, CancellationToken ct)
    {
        // Es la confirmación de VEN con cobro: además del permiso de cobrar, el de vender.
        if (!await permisos.TieneAsync(PermisosDeVentas.VentaCrear, ct))
        {
            return RespuestasApi.Error(http, StatusCodes.Status403Forbidden, RespuestasApi.TipoAcceso, Caja.Dominio.ErroresCaja.PermisoDenegado());
        }

        var peticion = await RespuestasApi.LeerAsync<VentaConCobroPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        // POS es el dueño de la transacción (VEN confirma dentro): sin clave de idempotencia, la ruta repite ante 1205/1213; con clave, ya lo hace el filtro (IT-145).
        var r = await ReintentoDeOperacion.EjecutarAsync(operacion, "pos.venta", (_, ct2) => caso.CobrarAsync(c.SesionRequerida, peticion, ct2), null, ct);
        return RespuestasCaja.Creado(http, r, r.EsCorrecto ? $"/api/v1/ven/documentos/{r.Valor.Id}" : string.Empty);
    }

    private static async Task<IResult> CobrarAsync(
        HttpContext http, IContextoOperacion c, IPermisos permisos, IConexionOperacion operacion, CobrarDocumentos caso, CobrarAbonos abonos, CobrarAnticipos anticipos, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<CobroPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        if (peticion.DocumentoTipo == CobrarAnticipos.DocumentoDeAnticipo)
        {
            // Recibir un anticipo: además de cobrar, el permiso de VEN (SPEC-VEN-003 §5.1). La carrera por el mismo anticipoId la repite la ruta y responde 409.
            if (!await permisos.TieneAsync(CobrarAnticipos.PermisoDeRecibir, ct))
            {
                return RespuestasApi.Error(http, StatusCodes.Status403Forbidden, RespuestasApi.TipoAcceso, Caja.Dominio.ErroresCaja.PermisoDenegado());
            }

            var recibido = await ReintentoDeOperacion.EjecutarAsync(operacion, "pos.cobro.anticipo", (_, ct2) => anticipos.CobrarAsync(c.SesionRequerida, peticion, ct2), null, ct);
            return RespuestasCaja.Creado(http, recibido, recibido.EsCorrecto ? $"/api/v1/ven/anticipos/{recibido.Valor.DocumentoId}" : string.Empty);
        }

        if (peticion.DocumentoTipo == CobrarAbonos.DocumentoDeAbono)
        {
            // El abono es un pago en un turno que FIN aplica a la deuda: además de cobrar, el permiso de abonar (SPEC-FIN-001 §5.1).
            if (!await permisos.TieneAsync(CobrarAbonos.PermisoDeAbonar, ct))
            {
                return RespuestasApi.Error(http, StatusCodes.Status403Forbidden, RespuestasApi.TipoAcceso, Caja.Dominio.ErroresCaja.PermisoDenegado());
            }

            var abonado = await ReintentoDeOperacion.EjecutarAsync(operacion, "pos.cobro.abono", (_, ct2) => abonos.CobrarAsync(c.SesionRequerida, peticion, ct2), null, ct);
            return RespuestasCaja.Creado(http, abonado, abonado.EsCorrecto ? $"/api/v1/pos/pagos/{abonado.Valor.Pagos[0].PagoId}" : string.Empty);
        }

        var r = await ReintentoDeOperacion.EjecutarAsync(operacion, "pos.cobro", (_, ct2) => caso.CobrarAsync(c.SesionRequerida, peticion, ct2), null, ct);
        return RespuestasCaja.Creado(http, r, r.EsCorrecto ? $"/api/v1/pos/pagos/{r.Valor.Pagos[0].PagoId}" : string.Empty);
    }

    private static async Task<IResult> ObtenerPagoAsync(Guid pagoId, HttpContext http, IContextoOperacion c, CobrarDocumentos caso, CancellationToken ct) =>
        RespuestasCaja.Respuesta(http, await caso.ObtenerPagoAsync(c.SesionRequerida, pagoId, ct));

    private static async Task<IResult> PendientesAsync(HttpContext http, IContextoOperacion c, CobrarDocumentos caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "clienteId", out var cliente) || !ParametrosDeConsulta.TryGuid(http, "capturadoPor", out var capturado)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        // Una fecha sin hora es el día completo en la zona de la sucursal; con hora, el instante tal cual (IT-510).
        var diaDesde = SoloDia(ParametrosDeConsulta.Texto(http, "desde"));
        var diaHasta = SoloDia(ParametrosDeConsulta.Texto(http, "hasta"));
        var filtro = new FiltroDePendientes(
            ParametrosDeConsulta.Texto(http, "q"), cliente, diaDesde is null ? desde : null, diaHasta is null ? hasta : null, capturado, diaDesde, diaHasta);
        return RespuestasCaja.Respuesta(http, await caso.PendientesAsync(c.SesionRequerida, filtro, pagina, ct));
    }

    private static DateOnly? SoloDia(string? texto) =>
        DateOnly.TryParseExact(texto, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia) ? dia : null;

    private static async Task<IResult> ComprobanteAsync(Guid documentoId, HttpContext http, IContextoOperacion c, ConsultarComprobantes caso, CancellationToken ct)
    {
        if (!ParametrosDeConsulta.TryBooleano(http, "copia", out var copia))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var reembolsos = new List<Guid>();
        foreach (var texto in http.Request.Query["reembolso"])
        {
            if (!Guid.TryParse(texto, out var pagoId))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            reembolsos.Add(pagoId);
        }

        return RespuestasCaja.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, documentoId, copia ?? false, ParametrosDeConsulta.Texto(http, "formato"), reembolsos, ct));
    }
}
