using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Aplicacion;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Api;

/// <summary>
/// Rutas de VEN de anticipos (SPEC-VEN-003 §5.1, «Anticipos»; IT-084). Recibir un anticipo y devolverlo en dinero son de la caja (<c>POST /pos/cobros</c> y <c>POST /pos/reembolsos</c>):
/// aquí solo se consultan, se aplican a un documento y se devuelven a saldo a favor. Sin <c>PUT</c>, <c>PATCH</c> ni <c>DELETE</c> (BR-CORE-005). Todo con <c>ven.anticipo.recibir</c>.
/// </summary>
internal static class RutasDeAnticipos
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        grupo.MapGet("/anticipos", ListarAsync).ConPermiso(PermisosDeVentas.AnticipoRecibir).LecturaHistorica();
        grupo.MapGet("/anticipos/{id:guid}", ObtenerAsync).ConPermiso(PermisosDeVentas.AnticipoRecibir).LecturaHistorica();
        grupo.MapPost("/anticipos/{id:guid}/aplicar", AplicarAsync).ConPermiso(PermisosDeVentas.AnticipoRecibir).SuspendibleEnEmergencia().Idempotente().WithMetadata(limite);
        grupo.MapPost("/anticipos/{id:guid}/devolver", DevolverAsync).ConPermiso(PermisosDeVentas.AnticipoRecibir).SuspendibleEnEmergencia().Idempotente().WithMetadata(limite);
    }

    private static IResult Falla(HttpContext http, ErrorRegla error) =>
        error.Codigo is ErroresVentas.AplicacionYaRegistrada or ErroresVentas.DevolucionYaRegistrada or ErroresVentas.AnticipoYaRegistrado
            ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, error)
            : RespuestasApi.ErrorDeRegla(http, error);

    private static async Task<IResult> ListarAsync(HttpContext http, Anticipos anticipos, CancellationToken ct)
    {
        var conSaldo = ParametrosDeConsulta.Texto(http, "conSaldo");
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "clienteId", out var cliente) || !ParametrosDeConsulta.TryGuid(http, "origenId", out var origenId)
            || conSaldo is not (null or "true" or "false"))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var filtro = new FiltroDeAnticipos(cliente, conSaldo == "true", ParametrosDeConsulta.Texto(http, "origenTipo"), origenId, ParametrosDeConsulta.Texto(http, "folio"));
        return RespuestasApi.Json(await anticipos.ListarAsync(filtro, pagina, ct));
    }

    private static async Task<IResult> ObtenerAsync(Guid id, HttpContext http, Anticipos anticipos, CancellationToken ct)
    {
        var anticipo = await anticipos.ObtenerAsync(id, ct);
        return anticipo is null ? RespuestasApi.ErrorDeRegla(http, ErroresVentas.NoExiste("El anticipo")) : RespuestasApi.Json(anticipo);
    }

    private static async Task<IResult> AplicarAsync(Guid id, HttpContext http, IConexionOperacion operacion, Anticipos anticipos, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<AplicarAnticipoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        if (peticion.Version is null)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresVentas.DatoInvalido("version", "Es obligatoria: la del anticipo que se consultó."));
        }

        var resultado = await ReintentoDeOperacion.EjecutarAsync(operacion, "ven.anticipo.aplicar", (_, c) => operacion.EjecutarAsync(x => anticipos.AplicarAsync(id, peticion, x), c), null, ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : Falla(http, resultado.Error!);
    }

    private static async Task<IResult> DevolverAsync(Guid id, HttpContext http, IConexionOperacion operacion, Anticipos anticipos, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<DevolverAnticipoPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        if (peticion.Version is not { } version)
        {
            return RespuestasApi.ErrorDeRegla(http, ErroresVentas.DatoInvalido("version", "Es obligatoria: la del anticipo que se consultó."));
        }

        // Sin dinero de caja: lo devuelto queda como saldo a favor del cliente (con dinero, POST /pos/reembolsos con tipo anticipo).
        var comando = new DevolverAnticipoComando(id, peticion.DevolucionId, peticion.Importe ?? 0m, peticion.MotivoId ?? Guid.Empty, peticion.Observaciones, peticion.AutorizacionId, version, 0m, null);
        var resultado = await ReintentoDeOperacion.EjecutarAsync(operacion, "ven.anticipo.devolver", (_, c) => operacion.EjecutarAsync(x => anticipos.DevolverAsync(comando, x), c), null, ct);
        return resultado.EsCorrecto ? RespuestasApi.Json(resultado.Valor) : Falla(http, resultado.Error!);
    }
}
