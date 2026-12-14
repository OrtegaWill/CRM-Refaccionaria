using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;

namespace Plataforma.Core.Contratos;

/// <summary>
/// Si la operación de la sucursal está suspendida por una emergencia del central (SPEC-SYN-005 §5 y §6 paso 4; ADR-015 punto 1; IT-597). Lo implementa
/// SYN, que guarda la orden de suspender que manda el central; las rutas que confirman documentos lo consultan con el filtro
/// <see cref="EmergenciaDeLaSucursal.SuspendibleEnEmergencia{TBuilder}"/>.
/// Solo lectura.
/// </summary>
public interface IEmergenciaDeLaSucursal
{
    /// <summary>Verdadero si la sucursal <paramref name="sucursalId"/> de <paramref name="empresaId"/> tiene la operación suspendida.</summary>
    Task<bool> SuspendidaAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion);
}

/// <summary>Un solo escritor a la vez (ADR-015 punto 1): el error y el filtro que detienen la operación en la sucursal mientras opera el central.</summary>
public static class EmergenciaDeLaSucursal
{
    public const string Codigo = "syn.emergencia.activa";

    public static ErrorRegla Error() =>
        new(Codigo, "La sucursal está en modo emergencia: opera el central hasta terminar la conciliación (ADR-015 punto 1).");

    /// <summary>409 con el formato de error de la API.</summary>
    public static IResult Respuesta(HttpContext http) =>
        RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, Error());

    /// <summary>Verdadero si la sucursal de la sesión tiene la operación suspendida.</summary>
    public static Task<bool> SuspendidaAsync(HttpContext http, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(http);
        var sesion = http.RequestServices.GetRequiredService<IContextoOperacion>().SesionRequerida;
        return http.RequestServices.GetRequiredService<IEmergenciaDeLaSucursal>().SuspendidaAsync(sesion.EmpresaId, sesion.SucursalId, cancelacion);
    }

    /// <summary>
    /// La ruta confirma un documento: con la operación suspendida responde 409 <see cref="Codigo"/> sin ejecutar nada. Corre después del canal (sesión y
    /// permiso), así que quien no tiene permiso sigue recibiendo 403. El 409 no se guarda bajo la clave de idempotencia.
    /// </summary>
    public static TBuilder SuspendibleEnEmergencia<TBuilder>(this TBuilder ruta)
        where TBuilder : IEndpointConventionBuilder =>
        ruta.WithMetadata(new MetadatoSuspendibleEnEmergencia()).AddEndpointFilter(async (contexto, siguiente) =>
            await SuspendidaAsync(contexto.HttpContext, contexto.HttpContext.RequestAborted) ? Respuesta(contexto.HttpContext) : await siguiente(contexto));
}

/// <summary>Marca de una ruta que la emergencia detiene (ADR-015 punto 1). Las pruebas la usan para listar las rutas.</summary>
public sealed record MetadatoSuspendibleEnEmergencia;
