namespace Plataforma.Catalogo.Contratos;

// Contrato de lectura que CAT publica para REP (SPEC-REP-001 §5): la clasificación actual de un lote de productos. REP cruza en memoria las filas de INV con esta clasificación.

/// <summary>Clasificación actual de un concepto: código, nombre, categoría, marca y clave de unidad.</summary>
public sealed record ClasificacionDeConcepto(Guid ConceptoId, string Codigo, string Nombre, Guid? CategoriaId, string? Categoria, Guid? MarcaId, string? Marca, string UnidadClave);

public interface IConsultasCatalogo
{
    /// <summary>La clasificación de los conceptos de la empresa, en lotes de hasta 1,000. Un identificador ajeno o inexistente no aparece.</summary>
    Task<IReadOnlyList<ClasificacionDeConcepto>> ClasificacionAsync(Guid empresaId, IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion);
}
