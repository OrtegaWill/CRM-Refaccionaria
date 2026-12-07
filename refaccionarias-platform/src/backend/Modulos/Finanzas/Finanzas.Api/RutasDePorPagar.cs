using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Aplicacion;
using Plataforma.Finanzas.Contratos;

namespace Plataforma.Finanzas.Api;

/// <summary>
/// Documentos por pagar (SPEC-FIN-002 §5.2). El documento nace por contrato (<c>IPorPagar</c>, lo llama COM): no hay ruta para crearlo ni para escribir saldo (los verbos de escritura
/// de lo confirmado responden 405). La consulta vale con <c>fin.cxp.administrar</c> o <c>fin.cxp.consultar</c> y se comprueba en el caso de uso; programar exige administrar.
/// </summary>
internal static class RutasDePorPagar
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        grupo.MapGet("/por-pagar", ListarAsync).ConSesion();
        grupo.MapGet("/por-pagar/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, ConsultarPorPagar caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, id, ct))).ConSesion();
        grupo.MapGet("/por-pagar/estado-cuenta/{proveedorId:guid}", EstadoDeCuentaAsync).ConSesion();
        grupo.MapPut("/por-pagar/{id:guid}/programacion", ProgramarAsync).ConPermiso(PermisosDeFinanzas.CxpAdministrar).Idempotente().WithMetadata(limite);
    }

    private static async Task<IResult> ListarAsync(HttpContext http, IContextoOperacion c, ConsultarPorPagar caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "proveedorId", out var proveedor) || !ParametrosDeConsulta.TryBooleano(http, "vencidos", out var vencidos)
            || !ParametrosDeConsulta.TryFecha(http, "venceHasta", out var venceHasta) || !ParametrosDeConsulta.TryFecha(http, "programadoHasta", out var programadoHasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(
            http, await caso.ListarAsync(c.SesionRequerida, new FiltroDePorPagar(proveedor, ParametrosDeConsulta.Texto(http, "estado"), vencidos, Dia(venceHasta), Dia(programadoHasta)), pagina, ct));
    }

    private static async Task<IResult> EstadoDeCuentaAsync(Guid proveedorId, HttpContext http, IContextoOperacion c, ConsultarEstadoDeCuentaProveedor caso, CancellationToken ct)
    {
        if (!ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.EstadoDeCuentaAsync(c.SesionRequerida, proveedorId, desde, hasta, ct));
    }

    private static DateOnly? Dia(DateTimeOffset? f) => f is null ? null : DateOnly.FromDateTime(f.Value.UtcDateTime);

    private static async Task<IResult> ProgramarAsync(Guid id, HttpContext http, IContextoOperacion c, ConsultarPorPagar caso, CancellationToken ct)
    {
        var (peticion, campos) = await RespuestasApi.LeerConCamposAsync<PeticionDeProgramacion>(http, ct);
        return peticion is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.ProgramarAsync(c.SesionRequerida, id, peticion, campos, ct));
    }
}
