using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Aplicacion;

namespace Plataforma.Finanzas.Api;

/// <summary>
/// Documentos por cobrar, estado de cuenta, abonos y saldos a favor (SPEC-FIN-001 §5.1). Solo lecturas: <b>FIN no tiene ruta para cobrar</b>. El dinero entra por <c>POST /pos/cobros</c> y sale por
/// <c>POST /pos/reembolsos</c>; <c>POST /fin/abonos</c> no existe y responde 405 (duda T1). Los permisos se comprueban en el caso de uso porque aquí vale uno u otro.
/// </summary>
internal static class RutasDeConsultas
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet("/por-cobrar", ListarPorCobrarAsync).ConSesion().LecturaHistorica();
        grupo.MapGet("/por-cobrar/estado-cuenta/{terceroId:guid}", EstadoDeCuentaAsync).ConSesion().LecturaHistorica();
        grupo.MapGet("/por-cobrar/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, ConsultarFinanzas caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerPorCobrarAsync(c.SesionRequerida, id, ct))).ConSesion().LecturaHistorica();
        grupo.MapGet("/abonos", ListarAbonosAsync).ConSesion().LecturaHistorica();
        grupo.MapGet("/abonos/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, ConsultarFinanzas caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAbonoAsync(c.SesionRequerida, id, ct))).ConSesion().LecturaHistorica();
        grupo.MapGet("/saldos-favor", ListarSaldosFavorAsync).ConSesion().LecturaHistorica();
    }

    private static async Task<IResult> ListarPorCobrarAsync(HttpContext http, IContextoOperacion c, ConsultarFinanzas caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "terceroId", out var tercero) || !ParametrosDeConsulta.TryBooleano(http, "vencidos", out var vencidos)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarPorCobrarAsync(c.SesionRequerida, new FiltroDePorCobrar(tercero, ParametrosDeConsulta.Texto(http, "estado"), vencidos, desde, hasta), pagina, ct));
    }

    private static async Task<IResult> EstadoDeCuentaAsync(Guid terceroId, HttpContext http, IContextoOperacion c, ConsultarFinanzas caso, CancellationToken ct)
    {
        if (!ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.EstadoDeCuentaAsync(c.SesionRequerida, terceroId, desde, hasta, ct));
    }

    private static async Task<IResult> ListarAbonosAsync(HttpContext http, IContextoOperacion c, ConsultarFinanzas caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "terceroId", out var tercero)
            || !ParametrosDeConsulta.TryFecha(http, "desde", out var desde) || !ParametrosDeConsulta.TryFecha(http, "hasta", out var hasta))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarAbonosAsync(c.SesionRequerida, new FiltroDeAbonos(tercero, desde, hasta, ParametrosDeConsulta.Texto(http, "folio")), pagina, ct));
    }

    private static async Task<IResult> ListarSaldosFavorAsync(HttpContext http, IContextoOperacion c, ConsultarFinanzas caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !ParametrosDeConsulta.TryGuid(http, "terceroId", out var tercero) || !ParametrosDeConsulta.TryBooleano(http, "conSaldo", out var conSaldo) || tercero is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Respuesta(http, await caso.ListarSaldosFavorAsync(c.SesionRequerida, tercero.Value, conSaldo, pagina, ct));
    }
}
