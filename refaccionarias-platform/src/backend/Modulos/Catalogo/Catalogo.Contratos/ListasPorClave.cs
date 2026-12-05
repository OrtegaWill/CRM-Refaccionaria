namespace Plataforma.Catalogo.Contratos;

/// <summary>Resuelve listas de precios por su clave (SPEC-TER-001 §14.4; IT-200): la importación de terceros la pide así. La comparación es la de la clave de la lista (exacta).</summary>
public interface IListasPrecioPorClave
{
    /// <returns>Solo las listas activas de la empresa, por la clave pedida; las demás no aparecen.</returns>
    Task<IReadOnlyDictionary<string, Guid>> ActivasPorClaveAsync(Guid empresaId, IReadOnlyCollection<string> claves, CancellationToken cancelacion);
}
