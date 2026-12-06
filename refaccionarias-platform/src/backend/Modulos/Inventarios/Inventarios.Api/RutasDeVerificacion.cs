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
/// Verificación y recálculo de saldos (SPEC-INV-001 §5.1, enmienda H-40). Consultar pide <c>inv.existencia.consultar</c>; verificar y recalcular,
/// <c>inv.saldo.recalcular</c>. Ninguna escribe una cantidad que llegue del cliente. Sin marca de lectura histórica (DEC-212).
/// </summary>
internal static class RutasDeVerificacion
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);

        grupo.MapGet("/verificaciones/ultima", async (HttpContext http, IContextoOperacion c, ConsultarVerificacion caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.UltimaAsync(c.SesionRequerida, ct))).ConPermiso(PermisosDeInventarios.ExistenciaConsultar);
        grupo.MapPost("/verificaciones", async (HttpContext http, IContextoOperacion c, VerificarAhora caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.EjecutarAsync(c.SesionRequerida, ct), StatusCodes.Status201Created))
            .ConPermiso(PermisosDeInventarios.SaldoRecalcular).Idempotente().WithMetadata(limite);
        grupo.MapPost("/verificaciones/recalcular", RecalcularAsync).ConPermiso(PermisosDeInventarios.SaldoRecalcular).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> RecalcularAsync(HttpContext http, IContextoOperacion c, RecalcularSaldos caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeRecalculo>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EjecutarAsync(c.SesionRequerida, peticion, ct));
    }
}
