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

/// <summary>Referencias cruzadas, vínculos con conceptos y números alternos (SPEC-AUT-001 §5.1; FR-AUT-004, FR-AUT-005). Sin borrado: un <c>DELETE</c> responde 405.</summary>
internal static class RutasDeReferenciasYVinculos
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        const string Revisar = PermisosDeAutomotriz.CompatibilidadRevisar;

        grupo.MapGet("/referencias-cruzadas", async (HttpContext http, IContextoOperacion c, AdministrarReferenciasCruzadas caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryGuid(http, "versionId", out var version)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Respuesta(http, await caso.ListarAsync(
                    c.SesionRequerida, ParametrosDeConsulta.Texto(http, "numero"), ParametrosDeConsulta.Texto(http, "tipo"), ParametrosDeConsulta.Texto(http, "estado"), version, p, ct))).ConPermiso(Revisar);
        grupo.MapPost("/referencias-cruzadas", async (HttpContext http, IContextoOperacion c, AdministrarReferenciasCruzadas caso, CancellationToken ct) =>
        {
            var datos = await RespuestasApi.LeerAsync<DatosDeReferenciaNueva>(http, ct);
            if (datos is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CrearAsync(c.SesionRequerida, datos, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/aut/referencias-cruzadas?numero={Uri.EscapeDataString(r.Valor.NumeroOrigen)}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Revisar).Idempotente().WithMetadata(limite);
        grupo.MapPut("/referencias-cruzadas/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarReferenciasCruzadas caso, CancellationToken ct) =>
        {
            var (datos, campos) = await RespuestasApi.LeerConCamposAsync<CambioDeReferencia>(http, ct);
            return datos is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EditarAsync(c.SesionRequerida, id, datos with { Presentes = campos }, ct));
        }).ConPermiso(Revisar).Idempotente().WithMetadata(limite);

        grupo.MapGet("/vinculos", async (HttpContext http, IContextoOperacion c, AdministrarVinculos caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto) || !ParametrosDeConsulta.TryGuid(http, "parteReferenciaId", out var parte)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Json(await caso.ListarAsync(c.SesionRequerida, concepto, parte, p, ct))).ConPermiso(Revisar);
        grupo.MapPost("/vinculos", async (HttpContext http, IContextoOperacion c, AdministrarVinculos caso, CancellationToken ct) =>
        {
            var datos = await RespuestasApi.LeerAsync<DatosDeVinculoNuevo>(http, ct);
            if (datos is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CrearAsync(c.SesionRequerida, datos, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/aut/vinculos?conceptoId={r.Valor.ConceptoId}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Revisar).Idempotente().WithMetadata(limite);
        grupo.MapPut("/vinculos/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarVinculos caso, CancellationToken ct) =>
        {
            var datos = await RespuestasApi.LeerAsync<CambioDeVinculo>(http, ct);
            return datos is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EditarAsync(c.SesionRequerida, id, datos, ct));
        }).ConPermiso(Revisar).Idempotente().WithMetadata(limite);

        grupo.MapGet("/numeros-alternos", async (HttpContext http, IContextoOperacion c, AdministrarNumerosAlternos caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var p) || !ParametrosDeConsulta.TryGuid(http, "conceptoId", out var concepto)
                ? RespuestasApi.PeticionMalFormada(http)
                : RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, concepto, ParametrosDeConsulta.Texto(http, "numero"), p, ct))).ConPermiso(Revisar);
        grupo.MapPost("/numeros-alternos", async (HttpContext http, IContextoOperacion c, AdministrarNumerosAlternos caso, CancellationToken ct) =>
        {
            var datos = await RespuestasApi.LeerAsync<DatosDeNumeroAlternoNuevo>(http, ct);
            if (datos is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CrearAsync(c.SesionRequerida, datos, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/aut/numeros-alternos?conceptoId={r.Valor.ConceptoId}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Revisar).Idempotente().WithMetadata(limite);
        grupo.MapPut("/numeros-alternos/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarNumerosAlternos caso, CancellationToken ct) =>
        {
            var datos = await RespuestasApi.LeerAsync<CambioDeNumeroAlterno>(http, ct);
            return datos is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.EditarAsync(c.SesionRequerida, id, datos, ct));
        }).ConPermiso(Revisar).Idempotente().WithMetadata(limite);
    }
}
