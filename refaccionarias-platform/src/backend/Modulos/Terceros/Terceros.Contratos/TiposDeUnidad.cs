namespace Plataforma.Terceros.Contratos;

/// <summary>Lo que otro módulo puede preguntar de un tipo de unidad sin leer las tablas de TER (IT-1233; BR-CORE-001).</summary>
public interface ITiposDeUnidad
{
    /// <summary>Verdadero si el tipo de unidad es de la empresa, activo o no. Uno de otra empresa responde igual que uno que no existe.</summary>
    Task<bool> ExisteAsync(Guid empresaId, Guid tipoUnidadId, CancellationToken cancelacion);
}
