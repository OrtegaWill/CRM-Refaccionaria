namespace Plataforma.Core.Contratos;

/// <summary>Resuelve monedas por su clave (SPEC-TER-001 §14.4; IT-200). La comparación es la de la clave del catálogo (exacta). También dice si un identificador se puede usar.</summary>
public interface IMonedasPorClave
{
    /// <returns>Las monedas activas generales o de la empresa, por la clave pedida; si hay de ambas, la de la empresa.</returns>
    Task<IReadOnlyDictionary<string, Guid>> ActivasPorClaveAsync(Guid empresaId, IReadOnlyCollection<string> claves, CancellationToken cancelacion);

    /// <returns>Verdadero si la moneda está activa y es general o de la empresa.</returns>
    Task<bool> ExisteActivaAsync(Guid empresaId, Guid monedaId, CancellationToken cancelacion);
}
