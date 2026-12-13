using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Taller.Aplicacion;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Api;

/// <summary>
/// Tablero y expediente de la unidad (SPEC-TAL-001 §6.1 punto 4; IT-575, OC-20). Con <c>tal.orden.consultar_todas</c> (§6.1 prevalece sobre §5; DEC-265 D1): el mecánico recibe 403. Leen, llaman
/// al caso de uso y responden; sin reglas.
/// </summary>
internal static class RutasDeTablero
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet("/tablero", TableroAsync).ConPermiso(PermisosDeTaller.OrdenConsultarTodas);
        grupo.MapGet("/unidades/{unidadId:guid}/expediente", ExpedienteAsync).ConPermiso(PermisosDeTaller.OrdenConsultarTodas);
    }

    private static async Task<IResult> TableroAsync(HttpContext http, ConsultarTablero caso, CancellationToken ct)
    {
        if (!ParametrosDeConsulta.TryGuid(http, "tecnicoId", out var tecnicoId) || !ParametrosDeConsulta.TryGuid(http, "bahiaId", out var bahiaId)
            || !ParametrosDeConsulta.TryBooleano(http, "soloRetrasadas", out var soloRetrasadas))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return RespuestasApi.Json(await caso.ConsultarAsync(new FiltroDeTablero(tecnicoId, bahiaId, soloRetrasadas == true), ct));
    }

    private static async Task<IResult> ExpedienteAsync(Guid unidadId, HttpContext http, ConsultarExpediente caso, CancellationToken ct)
    {
        if (!RespuestasApi.TryLeerPagina(http, out var pagina))
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        return await caso.ConsultarAsync(unidadId, pagina, ct) is { } r ? RespuestasApi.Json(r) : RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La unidad"));
    }
}
