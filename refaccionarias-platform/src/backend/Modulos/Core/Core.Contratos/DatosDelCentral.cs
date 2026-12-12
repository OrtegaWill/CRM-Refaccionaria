using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;

namespace Plataforma.Core.Contratos;

/// <summary>
/// Quién es dueño de los datos de empresa en esta base (SPEC-SYN-002 §5 y §8.6 paso 2). Lo implementa SYN, que conoce el enlace con el
/// central; CORE y CAT lo consultan para cerrar la escritura. Solo lectura.
/// </summary>
public interface IPropiedadDeLosDatos
{
    /// <summary>
    /// Verdadero si el central administra los datos de empresa de <paramref name="empresaId"/>: hay un enlace vigente de esa empresa
    /// (con modo «adoptar», desde que se enlaza hasta después de pasar la propiedad; con modo «nueva», siempre).
    /// </summary>
    Task<bool> LoAdministraElCentralAsync(Guid empresaId, CancellationToken cancelacion);
}

/// <summary>Escritura cerrada (SPEC-SYN-002 §5): el error y el filtro que la aplican en las rutas de la sucursal.</summary>
public static class DatosDelCentral
{
    public const string Codigo = "syn.dato.lo_administra_el_central";

    public static ErrorRegla Error() =>
        new(Codigo, "Este dato lo administra el central; se cambia en el portal y llega a la sucursal como versión (SPEC-SYN-002 §5).");

    /// <summary>409 con el formato de error de la API.</summary>
    public static IResult Respuesta(HttpContext http) =>
        RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, Error());

    /// <summary>Verdadero si la empresa de la sesión tiene sus datos administrados por el central.</summary>
    public static Task<bool> CerradaAsync(HttpContext http, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(http);
        var empresa = http.RequestServices.GetRequiredService<IContextoOperacion>().SesionRequerida.EmpresaId;
        return http.RequestServices.GetRequiredService<IPropiedadDeLosDatos>().LoAdministraElCentralAsync(empresa, cancelacion);
    }

    /// <summary>
    /// La ruta modifica un dato del central: con el central activo responde 409 <see cref="Codigo"/> sin ejecutar nada. Corre después del
    /// canal (sesión y permiso), así que quien no tiene permiso sigue recibiendo 403.
    /// </summary>
    public static TBuilder EscrituraDelCentral<TBuilder>(this TBuilder ruta)
        where TBuilder : IEndpointConventionBuilder =>
        ruta.WithMetadata(new MetadatoEscrituraDelCentral()).AddEndpointFilter(async (contexto, siguiente) =>
            await CerradaAsync(contexto.HttpContext, contexto.HttpContext.RequestAborted) ? Respuesta(contexto.HttpContext) : await siguiente(contexto));
}

/// <summary>Marca de una ruta que modifica un dato del central (SPEC-SYN-002 §5). Las pruebas la usan para listar las rutas cerradas.</summary>
public sealed record MetadatoEscrituraDelCentral;
