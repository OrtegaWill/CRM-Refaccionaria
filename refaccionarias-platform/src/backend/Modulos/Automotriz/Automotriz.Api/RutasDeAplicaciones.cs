using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Automotriz.Aplicacion;
using Plataforma.Automotriz.Contratos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Automotriz.Api;

/// <summary>Aplicaciones: alta, cambio, retiro y revisión (SPEC-AUT-001 §5.1; FR-AUT-006). No hay borrado: un <c>DELETE</c> responde 405.</summary>
internal static class RutasDeAplicaciones
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        const string Revisar = PermisosDeAutomotriz.CompatibilidadRevisar;

        grupo.MapGet("/aplicaciones", async (HttpContext http, IContextoOperacion c, AdministrarAplicaciones caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryGuid(http, "parteReferenciaId", out var parte) || !ParametrosDeConsulta.TryGuid(http, "configuracionId", out var cfg)
            || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !ParametrosDeConsulta.TryBooleano(http, "revisada", out var revisada) || !ParametrosDeConsulta.TryGuid(http, "versionId", out var version)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Respuesta(http, await caso.ListarAsync(
                    c.SesionRequerida,
                    new FiltroDeAplicaciones(parte, cfg, concepto, revisada, ParametrosDeConsulta.Texto(http, "estado"), version, ParametrosDeConsulta.Texto(http, "origen")), p, ct))).ConPermiso(Revisar);

        grupo.MapGet("/aplicaciones/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarAplicaciones caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConPermiso(Revisar);

        grupo.MapPost("/aplicaciones", async (HttpContext http, IContextoOperacion c, AdministrarAplicaciones caso, CancellationToken ct) =>
        {
            var datos = await RespuestasApi.LeerAsync<DatosDeAplicacionNueva>(http, ct);
            if (datos is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CrearAsync(c.SesionRequerida, datos, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/aut/aplicaciones/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Revisar).Idempotente().WithMetadata(limite);

        grupo.MapPut("/aplicaciones/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarAplicaciones caso, CancellationToken ct) =>
        {
            var (datos, campos) = await RespuestasApi.LeerConCamposAsync<CambioDeAplicacion>(http, ct);
            return datos is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EditarAsync(c.SesionRequerida, id, datos with { Presentes = campos }, ct));
        }).ConPermiso(Revisar).Idempotente().WithMetadata(limite);

        grupo.MapPost("/aplicaciones/{id:guid}/revisar", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarAplicaciones caso, CancellationToken ct) =>
        {
            var datos = await RespuestasApi.LeerAsync<RevisionDeAplicacion>(http, ct);
            return datos is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.RevisarAsync(c.SesionRequerida, id, datos, ct));
        }).ConPermiso(Revisar).Idempotente().WithMetadata(limite);
    }
}
