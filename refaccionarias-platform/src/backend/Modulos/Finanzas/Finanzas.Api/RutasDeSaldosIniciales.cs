using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Aplicacion;
using Plataforma.Finanzas.Contratos;
using Plataforma.Finanzas.Dominio;

namespace Plataforma.Finanzas.Api;

/// <summary>
/// Saldos iniciales de cartera (SPEC-FIN-001 §14.4): plantilla, carga por multiparte (<c>simular</c> obligatorio), lista, detalle y reversas. No hay <c>PUT</c>, <c>PATCH</c> ni
/// <c>DELETE</c>: se corrige con una reversa (R9). Con FIN apagado solo responden los tres <c>GET</c>, con el mismo permiso (DEC-224, H-23 A).
/// </summary>
internal static class RutasDeSaldosIniciales
{
    private const string Base = "/api/v1/fin/saldos-iniciales";

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        const string Cargar = PermisosDeFinanzas.SaldoInicialCargar;

        // El tope deja margen sobre los 5 MB del archivo para el resto del multiparte; la Idempotency-Key admite ese cuerpo.
        var limiteDeArchivo = new RequestSizeLimitAttribute(LectorDeSaldosIniciales.BytesMaximos + (64 * 1024));
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        grupo.MapGet("/saldos-iniciales/plantilla", () => Results.File(LectorDeSaldosIniciales.Plantilla(), "text/csv; charset=utf-8", "plantilla-saldos-iniciales.csv")).ConPermiso(Cargar).LecturaHistorica();
        grupo.MapPost("/saldos-iniciales", CargarAsync).ConPermiso(Cargar).Idempotente().WithMetadata(limiteDeArchivo);
        grupo.MapGet("/saldos-iniciales", ListarAsync).ConPermiso(Cargar).LecturaHistorica();
        grupo.MapGet("/saldos-iniciales/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, ConsultarSaldosIniciales caso, CancellationToken ct) =>
            !RespuestasApi.TryLeerPagina(http, out var pagina) ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, pagina, ct))).ConPermiso(Cargar).LecturaHistorica();
        grupo.MapPost("/saldos-iniciales/{id:guid}/revertir", async (Guid id, HttpContext http, RevertirSaldosIniciales caso, CancellationToken ct) =>
            await RevertirAsync(http, p => caso.CargaAsync(id, p, ct), ct)).ConPermiso(Cargar).Idempotente().WithMetadata(limite);
        grupo.MapPost("/saldos-iniciales/partidas/{partidaId:guid}/revertir", async (Guid partidaId, HttpContext http, RevertirSaldosIniciales caso, CancellationToken ct) =>
            await RevertirAsync(http, p => caso.PartidaAsync(partidaId, p, ct), ct)).ConPermiso(Cargar).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> CargarAsync(HttpContext http, IContextoOperacion contexto, CargarSaldosIniciales caso, CancellationToken ct)
    {
        if (!http.Request.HasFormContentType)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        IFormCollection formulario;
        try
        {
            formulario = await http.Request.ReadFormAsync(ct);
        }
        catch (InvalidDataException)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }
        catch (BadHttpRequestException)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        if (formulario.Files["archivo"] is not { } archivo)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        using var memoria = new MemoryStream();
        await archivo.CopyToAsync(memoria, ct);
        var resultado = await caso.EjecutarAsync(
            contexto.SesionRequerida,
            new PeticionDeCargaDeSaldos(
                archivo.FileName, memoria.ToArray(), Campo(formulario, "simular"), Campo(formulario, "fechaCorte"), Campo(formulario, "huella"), Campo(formulario, "totalPorCobrarEsperado"),
                Campo(formulario, "totalAFavorEsperado"), Campo(formulario, "partidasCargoEsperadas"), Campo(formulario, "partidasFavorEsperadas")),
            ct);
        if (!resultado.EsCorrecto)
        {
            return RespuestasApi.ErrorDeRegla(http, resultado.Error!);
        }

        return resultado.Valor.Estado == "aplicada" ? RespuestasApi.Creado($"{Base}/{resultado.Valor.Id}", resultado.Valor) : RespuestasApi.Json(resultado.Valor);
    }

    private static string? Campo(IFormCollection formulario, string nombre) => formulario[nombre].ToString() is { Length: > 0 } valor ? valor : null;

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, ConsultarSaldosIniciales caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarAsync(c.SesionRequerida, ParametrosDeConsulta.Texto(http, "estado"), desde, hasta, pagina, ct));
    }

    private static async Task<IResult> RevertirAsync(HttpContext http, Func<PeticionDeReversaDeSaldo, Task<Resultado<CargaDeSaldosDto>>> reversa, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<PeticionDeReversaDeSaldo>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await reversa(peticion);

        // El código de la operación repetida no termina como los demás conflictos: se responde 409 aquí (SPEC-FIN-001 §14.6).
        return !r.EsCorrecto && r.Error!.Codigo == ErroresFinanzas.SaldoInicialOperacionRepetida
            ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, "conflicto", r.Error)
            : RespuestasApi.Respuesta(http, r);
    }
}
