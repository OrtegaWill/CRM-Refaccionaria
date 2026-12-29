using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Taller.Aplicacion;
using Plataforma.Taller.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Api;

/// <summary>
/// Control de calidad y regreso a trabajo (SPEC-TAL-004 §6.1 punto 4; IT-536, OC-17). Leen, llaman al caso de uso y responden; sin reglas. La escritura es idempotente.
/// </summary>
internal static class RutasDeCalidad
{
    private const string Ruta = "/ordenes/{id:guid}/calidad";

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        // IT-1171: 100 respuestas, 100 pruebas y 50 retrabajos con sus textos al máximo pasan de 256 KiB.
        var limiteListas = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo * 16);
        grupo.MapGet(Ruta, ListarAsync).ConPermiso(PermisosDeTaller.OrdenConsultar).LecturaHistorica();
        grupo.MapPost(Ruta, RegistrarAsync).ConPermiso(PermisosDeTaller.CalidadLiberar).Idempotente().WithMetadata(limiteListas);
    }

    private static async Task<IResult> ListarAsync(Guid id, HttpContext http, ControlDeCalidad caso, CancellationToken ct)
    {
        var lista = await caso.ListarAsync(id, ct);
        return lista is null ? RespuestasApi.ErrorDeRegla(http, ErroresTaller.NoExiste("La orden")) : RespuestasApi.Json(new { elementos = lista });
    }

    private static async Task<IResult> RegistrarAsync(Guid id, HttpContext http, IConexionOperacion operacion, ControlDeCalidad caso, CancellationToken ct)
    {
        var peticion = await RespuestasApi.LeerAsync<ControlCalidadPeticion>(http, ct);
        if (peticion is null)
        {
            return RespuestasApi.PeticionMalFormada(http);
        }

        var r = await RutasDeOrdenes.EnOperacionAsync(operacion, "tal.calidad.registrar", c => caso.RegistrarAsync(id, peticion, c), ct);
        return r.EsCorrecto ? RespuestasApi.Json(r.Valor, StatusCodes.Status201Created) : RutasDeOrdenes.Falla(http, r.Error!);
    }
}
