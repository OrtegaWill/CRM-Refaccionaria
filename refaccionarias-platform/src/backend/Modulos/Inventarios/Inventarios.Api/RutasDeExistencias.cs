using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Api;

/// <summary>
/// Saldos, kardex, movimiento manual, reservas, negativos y valuación (SPEC-INV-001 §5.1). No existe <c>PUT</c>, <c>PATCH</c> ni <c>DELETE</c> sobre movimientos, saldos,
/// valuación ni negativos: la ruta no admite el método y responde 405 (BR-INV-001). Reservar no tiene ruta HTTP: es solo el contrato en proceso.
/// </summary>
internal static class RutasDeExistencias
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        const string Consultar = PermisosDeInventarios.ExistenciaConsultar;

        grupo.MapGet("/saldos", ListarSaldosAsync).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapGet("/movimientos", ListarMovimientosAsync).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapGet("/movimientos/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, ConsultarExistencias caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerMovimientoAsync(c.SesionRequerida, id, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/movimientos", RegistrarMovimientoAsync).ConPermiso(PermisosDeInventarios.MovimientoRegistrar).Idempotente().WithMetadata(limite);

        grupo.MapGet("/reservas", ListarReservasAsync).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapGet("/reservas/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, ConsultarExistencias caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerReservaAsync(c.SesionRequerida, id, ct))).ConPermiso(Consultar).LecturaHistorica();
        grupo.MapPost("/reservas/{id:guid}/liberar", LiberarReservaAsync).ConPermiso(PermisosDeInventarios.ReservaLiberar).Idempotente().WithMetadata(limite);
        grupo.MapGet("/negativos", ListarNegativosAsync).ConPermiso(Consultar);
        grupo.MapGet("/valuacion", ValuarAsync).ConSesion().LecturaHistorica();
    }

    private static async Task<IResult> ListarSaldosAsync(HttpContext http, IContextoOperacion c, ConsultarExistencias caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !ParametrosDeConsulta.TryGuid(http, "almacenId", out var almacen)
            || !ParametrosDeConsulta.TryBooleano(http, "soloConExistencia", out var solo))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarSaldosAsync(c.SesionRequerida, new FiltroDeSaldos(concepto, almacen, ParametrosDeConsulta.Texto(http, "q"), solo ?? false), pagina, ct));
    }

    private static async Task<IResult> ListarMovimientosAsync(HttpContext http, IContextoOperacion c, ConsultarExistencias caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !ParametrosDeConsulta.TryGuid(http, "almacenId", out var almacen)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta) || concepto is null || almacen is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var orden = ParametrosDeConsulta.Texto(http, "orden");
        if (orden is not (null or "-creadoEn" or "creadoEn"))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(
            http, await caso.ListarMovimientosAsync(c.SesionRequerida, new FiltroDeKardex(concepto.Value, almacen.Value, desde, hasta, ParametrosDeConsulta.Texto(http, "tipo"), orden == "-creadoEn"), pagina, ct));
    }

    private static async Task<IResult> RegistrarMovimientoAsync(HttpContext http, IContextoOperacion c, RegistrarMovimientoManual caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeMovimiento>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.EjecutarAsync(c.SesionRequerida, peticion, ct);
        return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/inv/movimientos/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
    }

    private static async Task<IResult> ListarReservasAsync(HttpContext http, IContextoOperacion c, ConsultarExistencias caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !ParametrosDeConsulta.TryGuid(http, "almacenId", out var almacen)
            || !ParametrosDeConsulta.TryGuid(http, "origenId", out var origenId) || !ParametrosDeConsulta.TryBooleano(http, "vencidas", out var vencidas))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(
            http, await caso.ListarReservasAsync(
                c.SesionRequerida, new FiltroDeReservas(concepto, almacen, ParametrosDeConsulta.Texto(http, "estado"), ParametrosDeConsulta.Texto(http, "origenTipo"), origenId, vencidas ?? false), pagina, ct));
    }

    private static async Task<IResult> LiberarReservaAsync(Guid id, HttpContext http, IContextoOperacion c, LiberarReservaManual caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeLiberacion>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EjecutarAsync(c.SesionRequerida, id, peticion, ct));
    }

    private static async Task<IResult> ListarNegativosAsync(HttpContext http, IContextoOperacion c, ConsultarExistencias caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !ParametrosDeConsulta.TryGuid(http, "almacenId", out var almacen))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarNegativosAsync(c.SesionRequerida, new FiltroDeNegativos(ParametrosDeConsulta.Texto(http, "estado"), concepto, almacen), pagina, ct));
    }

    private static async Task<IResult> ValuarAsync(HttpContext http, IContextoOperacion c, ConsultarExistencias caso, CancellationToken ct)
    {
        var texto = ParametrosDeConsulta.Texto(http, "fecha");
        if (texto is null || !DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var fecha)
            || !RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "almacenId", out var almacen)
            || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !ParametrosDeConsulta.TryGuid(http, "categoriaId", out var categoria))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ValuarAsync(c.SesionRequerida, fecha, texto.Length == 10, almacen, concepto, categoria, pagina, ct));
    }
}
