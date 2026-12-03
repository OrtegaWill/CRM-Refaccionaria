using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Automotriz.Aplicacion;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Automotriz.Api;

/// <summary>Vehículo de la unidad de TER, con la misma llave (SPEC-AUT-001 §5.1; FR-AUT-011). Usa el permiso de administrar unidades de TER. No hay borrado.</summary>
internal static class RutasDeVehiculoDeUnidad
{
    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        const string Administrar = PermisosDeTerceros.UnidadAdministrar;

        grupo.MapGet("/unidades/{unidadId:guid}/vehiculo", async (Guid unidadId, HttpContext http, IContextoOperacion c, AdministrarVehiculoDeUnidad caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida, unidadId, ct))).ConPermiso(Administrar);

        grupo.MapPut("/unidades/{unidadId:guid}/vehiculo", async (Guid unidadId, HttpContext http, IContextoOperacion c, AdministrarVehiculoDeUnidad caso, CancellationToken ct) =>
        {
            var (datos, campos) = await RespuestasApi.LeerConCamposAsync<DatosDeVehiculoDeUnidad>(http, ct);
            if (datos is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.GuardarAsync(c.SesionRequerida, unidadId, datos with { Presentes = campos }, ct);
            return !r.EsCorrecto
                ? RespuestasApi.ErrorDeRegla(http, r.Error!)
                : r.Valor.Creado ? RespuestasApi.Creado($"/api/v1/aut/unidades/{unidadId}/vehiculo", r.Valor.Vehiculo) : RespuestasApi.Json(r.Valor.Vehiculo);
        }).ConPermiso(Administrar).Idempotente().WithMetadata(limite);
    }
}
