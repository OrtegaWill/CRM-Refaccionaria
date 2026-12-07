using Plataforma.Compartido;

namespace Plataforma.Terceros.Contratos;

/// <summary>
/// Criterios de segmento propios de TER. Entre criterios, todos deben cumplirse; dentro de uno, basta uno de los valores. Un criterio nulo o vacío
/// no filtra. «Zona» no está: TER no la define (pendiente de dato).
/// </summary>
public sealed record CriteriosDeTer(IReadOnlyList<Guid>? Clasificaciones, IReadOnlyList<string>? Roles, bool? ConUnidades);

public sealed record TerceroDeSegmento(Guid TerceroId, string Nombre);

public sealed record PaginaDeTercerosDeSegmento(int Total, IReadOnlyList<TerceroDeSegmento> Elementos);

/// <summary>
/// Terceros que cumplen criterios propios de TER, para los segmentos de CRM (SPEC-CRM-002 §6.6). Solo de la empresa pedida (sin sesión, como <see cref="ITerceros"/>), solo activos, nunca
/// el «público en general», por nombre e identificador. Solo lectura y sin bloqueos.
/// </summary>
public interface ICriteriosDeSegmento
{
    /// <summary><c>tomar</c> va de 1 a 200 y <c>saltar</c> no es negativo; fuera de eso, <c>core.datos_invalidos</c>. Un rol distinto de cliente, proveedor o prospecto también.</summary>
    Task<Resultado<PaginaDeTercerosDeSegmento>> ListarAsync(Guid empresaId, CriteriosDeTer criterios, int saltar, int tomar, CancellationToken cancelacion);
}
