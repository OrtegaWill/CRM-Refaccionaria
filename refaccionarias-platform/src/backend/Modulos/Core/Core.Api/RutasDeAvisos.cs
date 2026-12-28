using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Aplicacion.Transversales;

namespace Plataforma.Core.Api;

/// <summary>
/// Rutas de SPEC-CORE-003 §5 (grupo Avisos, DEC-067): la bandeja de la persona de la sesión. Solo sesión, sin permiso propio; no hay ruta para publicar
/// (solo los módulos publican, por <c>IAvisos</c>) ni para editar o borrar un aviso. Las dos escrituras llevan clave de idempotencia.
/// </summary>
internal static class RutasDeAvisos
{
    private static readonly string[] Severidades = ["info", "atencion", "critica"];

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        grupo.MapGet("/avisos", ListarAsync).ConSesion();
        grupo.MapGet("/avisos/resumen", async (ConsultarAvisos caso, CancellationToken ct) => RutasComunes.Json(await caso.ResumenAsync(ct))).ConSesion();
        grupo.MapPost("/avisos/{id:guid}/leer", async (Guid id, HttpContext http, MarcarAvisosLeidos caso, CancellationToken ct) =>
        {
            var resultado = await caso.LeerAsync(id, ct);
            return resultado.EsCorrecto ? Results.NoContent() : RutasComunes.ErrorDeRegla(http, resultado.Error!);
        }).ConSesion().Idempotente().WithMetadata(new RequestSizeLimitAttribute(RutasComunes.LimiteDeCuerpo));
        grupo.MapPost("/avisos/leer-todos", async (HttpContext http, MarcarAvisosLeidos caso, CancellationToken ct) =>
        {
            var resultado = await caso.LeerTodosAsync(ct);
            return resultado.EsCorrecto ? Results.NoContent() : RutasComunes.ErrorDeRegla(http, resultado.Error!);
        }).ConSesion().Idempotente().WithMetadata(new RequestSizeLimitAttribute(RutasComunes.LimiteDeCuerpo));
    }

    private static async Task<IResult> ListarAsync(HttpContext http, ConsultarAvisos caso, CancellationToken ct)
    {
        var q = http.Request.Query;
        bool? leido = null;
        if (q.TryGetValue("leido", out var l))
        {
            if (!bool.TryParse(l.ToString(), out var valor))
            {
                return RutasComunes.PeticionMalFormada(http);
            }

            leido = valor;
        }

        string? severidad = null;
        if (q.TryGetValue("severidad", out var s))
        {
            severidad = s.ToString();
            if (!Severidades.Contains(severidad))
            {
                return RutasComunes.PeticionMalFormada(http);
            }
        }

        if (!RutasComunes.TryLeerPagina(http, out var pagina))
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        return RutasComunes.Json(await caso.ListarAsync(leido, severidad, pagina, ct));
    }
}
