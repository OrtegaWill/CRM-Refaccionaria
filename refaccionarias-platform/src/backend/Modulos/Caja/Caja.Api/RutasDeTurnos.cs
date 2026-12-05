using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Caja.Aplicacion;
using Plataforma.Caja.Contratos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Api;

/// <summary>
/// Turnos, movimientos de caja, arqueo, corte y reapertura (SPEC-POS-001 §5.1). El turno de una operación es el de la sesión: ninguna ruta acepta <c>cajeroId</c>.
/// Los pagos, movimientos y cortes no tienen <c>PUT</c>, <c>PATCH</c> ni <c>DELETE</c>: responden 405.
/// </summary>
internal static class RutasDeTurnos
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        grupo.MapPost("/turnos", AbrirAsync).ConPermiso(PermisosDeCaja.TurnoAbrir).Idempotente().WithMetadata(limite);
        grupo.MapGet("/turnos/actual", ActualAsync).ConSesion();
        grupo.MapGet("/turnos/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarTurnos caso, CancellationToken ct) =>
            RespuestasCaja.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConSesion().LecturaHistorica();
        grupo.MapGet("/turnos", ListarAsync).ConSesion().LecturaHistorica();
        grupo.MapPost("/turnos/{id:guid}/movimientos", RegistrarMovimientoAsync).ConPermiso(PermisosDeCaja.MovimientoRegistrar).Idempotente().WithMetadata(limite);
        grupo.MapGet("/turnos/{id:guid}/movimientos", ListarMovimientosAsync).ConSesion().LecturaHistorica();
        grupo.MapPost("/turnos/{id:guid}/arqueo", ArqueoAsync).ConPermiso(PermisosDeCaja.CorteRealizar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/turnos/{id:guid}/corte", CorteAsync).ConPermiso(PermisosDeCaja.CorteRealizar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/turnos/{id:guid}/reabrir", ReabrirAsync).ConPermiso(PermisosDeCaja.TurnoReabrir).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> AbrirAsync(HttpContext http, IContextoOperacion c, AdministrarTurnos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeTurno>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.AbrirAsync(c.SesionRequerida, peticion, ct);
        return RespuestasCaja.Creado(http, r, r.EsCorrecto ? $"/api/v1/pos/turnos/{r.Valor.Id}" : string.Empty);
    }

    private static async Task<IResult> ActualAsync(HttpContext http, IContextoOperacion c, AdministrarTurnos caso, CancellationToken ct) =>
        RespuestasCaja.Respuesta(http, await caso.ActualAsync(c.SesionRequerida, ct));

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, AdministrarTurnos caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "cajaId", out var caja) || !ParametrosDeConsulta.TryGuid(http, "cajeroId", out var cajero)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasCaja.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, new FiltroDeTurnos(ParametrosDeConsulta.Texto(http, "estado"), caja, cajero, desde, hasta), pagina, ct));
    }

    private static async Task<IResult> RegistrarMovimientoAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarMovimientos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeMovimiento>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await caso.RegistrarAsync(c.SesionRequerida, id, peticion, ct);
        return RespuestasCaja.Creado(http, r, $"/api/v1/pos/turnos/{id}/movimientos");
    }

    private static async Task<IResult> ListarMovimientosAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarMovimientos caso, CancellationToken ct) =>
        !RespuestasApi.TryLeerPagina(http, out var pagina) ? RespuestasApi.PeticionMalFormada(http) : RespuestasCaja.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, id, pagina, ct));

    private static async Task<IResult> ArqueoAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarCortes caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeArqueo>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasCaja.Respuesta(http, await caso.ArqueoAsync(c.SesionRequerida, id, peticion, ct), StatusCodes.Status201Created);
    }

    private static async Task<IResult> CorteAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarCortes caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeCorte>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasCaja.Respuesta(http, await caso.CortarAsync(c.SesionRequerida, id, peticion, ct), StatusCodes.Status201Created);
    }

    private static async Task<IResult> ReabrirAsync(Guid id, HttpContext http, IContextoOperacion c, AdministrarCortes caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeReapertura>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasCaja.Respuesta(http, await caso.ReabrirAsync(c.SesionRequerida, id, peticion, ct));
    }
}
