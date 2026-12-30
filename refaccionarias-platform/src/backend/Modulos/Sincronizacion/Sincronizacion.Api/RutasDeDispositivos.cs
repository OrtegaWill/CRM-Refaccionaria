using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Contratos;

namespace Plataforma.Sincronizacion.Api;

internal sealed record PeticionDeDispositivo(string? Nombre, string? Tipo);

/// <summary>Cuerpo de <c>PATCH /dispositivos/{id}</c> (IT-845): lo que se cambia y la versión que el cliente leyó.</summary>
internal sealed record PeticionDeEdicionDeDispositivo(string? Nombre, string? Tipo, int? Version);

/// <summary>Cuerpo opcional de suspender, reactivar y revocar: la versión que el cliente leyó.</summary>
internal sealed record PeticionDeCambioDeEstado(int? Version);

/// <summary>
/// Administración de PCs (SPEC-SYN-001 §5), con el permiso <c>syn.dispositivo.administrar</c>. La empresa y la sucursal salen de la
/// sesión: una PC de otra sucursal o empresa responde 404, igual que una inexistente.
/// </summary>
internal static class RutasDeDispositivos
{
    private const string Permiso = PermisosDeSincronizacion.DispositivoAdministrar;

    public static void Mapear(IEndpointRouteBuilder grupo)
    {
        var limite = new RequestSizeLimitAttribute(RutasComunes.LimiteDeCuerpo);

        grupo.MapGet("/dispositivos", ListarAsync).ConPermiso(Permiso);
        grupo.MapPost("/dispositivos", RegistrarAsync).ConPermiso(Permiso).WithMetadata(limite);
        grupo.MapGet("/dispositivos/{id:guid}", ObtenerAsync).ConPermiso(Permiso);
        grupo.MapPatch("/dispositivos/{id:guid}", EditarAsync).ConPermiso(Permiso).WithMetadata(limite);
        grupo.MapPost("/dispositivos/{id:guid}/codigo", GenerarCodigoAsync).ConPermiso(Permiso).WithMetadata(limite);
        grupo.MapDelete("/dispositivos/{id:guid}/codigo", AnularCodigoAsync).ConPermiso(Permiso).WithMetadata(limite);
        grupo.MapPost("/dispositivos/{id:guid}/suspender", (Guid id, HttpContext http, IContextoOperacion contexto, SuspenderDispositivo caso, CancellationToken ct) =>
            CambiarAsync(id, http, contexto, caso, ct)).ConPermiso(Permiso).WithMetadata(limite);
        grupo.MapPost("/dispositivos/{id:guid}/reactivar", (Guid id, HttpContext http, IContextoOperacion contexto, ReactivarDispositivo caso, CancellationToken ct) =>
            CambiarAsync(id, http, contexto, caso, ct)).ConPermiso(Permiso).WithMetadata(limite);
        grupo.MapPost("/dispositivos/{id:guid}/revocar", (Guid id, HttpContext http, IContextoOperacion contexto, RevocarDispositivo caso, CancellationToken ct) =>
            CambiarAsync(id, http, contexto, caso, ct)).ConPermiso(Permiso).WithMetadata(limite);
    }

    private static async Task<IResult> ListarAsync(
        HttpContext http, IContextoOperacion contexto, ConsultasDeDispositivos consultas, CancellationToken cancelacion)
    {
        if (!RutasComunes.TryLeerPagina(http, out var pagina))
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var estado = http.Request.Query["estado"].ToString();
        var tipo = http.Request.Query["tipo"].ToString();
        return RutasComunes.Respuesta(http, await consultas.ListarAsync(contexto.SesionRequerida, estado, tipo, pagina, cancelacion));
    }

    private static async Task<IResult> ObtenerAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, ConsultasDeDispositivos consultas, CancellationToken cancelacion) =>
        RutasComunes.Respuesta(http, await consultas.ObtenerAsync(contexto.SesionRequerida, id, cancelacion));

    private static async Task<IResult> RegistrarAsync(
        HttpContext http, IContextoOperacion contexto, RegistrarDispositivo caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeDispositivo>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        var resultado = await caso.EjecutarAsync(contexto.SesionRequerida, peticion.Nombre, peticion.Tipo, cancelacion);
        return resultado.EsCorrecto
            ? RutasComunes.Creado($"/api/v1/syn/dispositivos/{resultado.Valor.Id}", resultado.Valor)
            : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> GenerarCodigoAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, GenerarCodigo caso, CancellationToken cancelacion)
    {
        var resultado = await caso.EjecutarAsync(contexto.SesionRequerida, id, cancelacion);
        http.Response.Headers.CacheControl = "no-store";
        return resultado.EsCorrecto
            ? RutasComunes.Json(resultado.Valor, StatusCodes.Status201Created)
            : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> AnularCodigoAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, AnularCodigoDeDispositivo caso, CancellationToken cancelacion)
    {
        var resultado = await caso.EjecutarAsync(contexto.SesionRequerida, id, cancelacion);
        http.Response.Headers.CacheControl = "no-store";
        return resultado.EsCorrecto ? Results.NoContent() : RutasComunes.ErrorDeRegla(http, resultado.Error!);
    }

    private static async Task<IResult> EditarAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, EditarDispositivo caso, CancellationToken cancelacion)
    {
        var peticion = await RutasComunes.LeerAsync<PeticionDeEdicionDeDispositivo>(http, cancelacion);
        if (peticion is null)
        {
            return RutasComunes.PeticionMalFormada(http);
        }

        return RutasComunes.Respuesta(http, await caso.EjecutarAsync(contexto.SesionRequerida, id, peticion.Nombre, peticion.Tipo, peticion.Version, cancelacion));
    }

    private static async Task<IResult> CambiarAsync(
        Guid id, HttpContext http, IContextoOperacion contexto, CambiarEstadoDePc caso, CancellationToken cancelacion)
    {
        // El cuerpo es opcional: sin cuerpo, la acción no compara versiones.
        int? version = null;
        if (http.Request.ContentLength is > 0)
        {
            var peticion = await RutasComunes.LeerAsync<PeticionDeCambioDeEstado>(http, cancelacion);
            if (peticion is null)
            {
                return RutasComunes.PeticionMalFormada(http);
            }

            version = peticion.Version;
        }

        return RutasComunes.Respuesta(http, await caso.EjecutarAsync(contexto.SesionRequerida, id, version, cancelacion));
    }
}
