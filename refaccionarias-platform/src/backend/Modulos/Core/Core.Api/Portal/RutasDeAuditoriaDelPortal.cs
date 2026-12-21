using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Aplicacion.Portal;

namespace Plataforma.Core.Api.Portal;

/// <summary>
/// Auditoría del portal (SPEC-SYN-003 §6; IT-740): <c>GET /portal/auditoria</c>, la bitácora de una empresa de la organización de la sesión, con los
/// filtros y el tope de 31 días de <c>GET /core/bitacora</c>. Solo lectura. El alcance y el permiso (<c>core.bitacora.consultar</c>) los resuelve el caso
/// de uso; el grupo ya exige la sesión completa del portal y ninguna respuesta se guarda en caché.
/// </summary>
internal static class RutasDeAuditoriaDelPortal
{
    public static void Mapear(RouteGroupBuilder grupo) => grupo.MapGet("/auditoria", ConsultarAsync);

    private static async Task<IResult> ConsultarAsync(HttpContext http, AuditoriaDelPortal caso, CancellationToken cancelacion)
    {
        if (!ParametrosDeConsulta.TryGuid(http, "empresaId", out var empresa) || !ParametrosDeConsulta.TryGuid(http, "sucursalId", out var sucursal)
            || !ParametrosDeConsulta.TryGuid(http, "usuarioId", out var usuario) || !ParametrosDeConsulta.TryGuid(http, "entidadId", out var entidadId)
            || !TryFecha(http, "desde", out var desde) || !TryFecha(http, "hasta", out var hasta) || !RutasComunes.TryLeerPagina(http, out var pagina))
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var consulta = new ConsultaDeAuditoriaDelPortal(
            empresa, sucursal, desde, hasta, usuario, ParametrosDeConsulta.Texto(http, "entidad"), entidadId, ParametrosDeConsulta.Texto(http, "accion"), pagina);
        return RutasComunes.Respuesta(http, await caso.EjecutarAsync(http.SesionDePortal()!, consulta, cancelacion));
    }

    /// <summary>Como en la bitácora de la sucursal: un «+» sin codificar llega como espacio y la fecha ISO lleva hora.</summary>
    private static bool TryFecha(HttpContext http, string nombre, out DateTimeOffset? valor)
    {
        valor = null;
        var texto = ParametrosDeConsulta.Texto(http, nombre);
        if (texto is null)
        {
            return true;
        }

        var limpio = texto.Replace(' ', '+');
        if (!DateTimeOffset.TryParse(limpio, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var fecha)
            || !limpio.Contains('T', StringComparison.Ordinal))
        {
            return false;
        }

        valor = fecha;
        return true;
    }
}
