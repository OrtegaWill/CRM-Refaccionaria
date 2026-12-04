namespace Plataforma.Core.Contratos;

/// <summary>Resuelve monedas por su clave (SPEC-TER-001 §14.4; IT-200). La comparación es la de la clave del catálogo (exacta).</summary>
public interface IMonedasPorClave
{
    /// <returns>Las monedas activas generales o de la empresa, por la clave pedida; si hay de ambas, la de la empresa.</returns>
    Task<IReadOnlyDictionary<string, Guid>> ActivasPorClaveAsync(Guid empresaId, IReadOnlyCollection<string> claves, CancellationToken cancelacion);
}
