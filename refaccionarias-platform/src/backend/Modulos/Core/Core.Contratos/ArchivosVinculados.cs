namespace Plataforma.Core.Contratos;

/// <summary>Un archivo vinculado a una entidad, tal como lo ve el módulo dueño de la entidad. <paramref name="Resumen"/>: SHA-256 del contenido, 64 caracteres hexadecimales en minúsculas.</summary>
public sealed record ArchivoVinculado(Guid Id, string Nombre, string Tipo, long Tamano, string Resumen, DateTimeOffset CreadoEn);

/// <summary>
/// Consulta de los archivos de una entidad para el módulo dueño de ella (K12, SPEC-TAL-001 §6.1 punto 7): sirve para comprobar que un identificador
/// recibido es de un archivo de <em>esa</em> entidad. Los módulos no leen <c>core_archivo</c>. Solo lectura, siempre de la empresa de la sesión y,
/// salvo que la entidad se declare <see cref="AlcanceDeArchivos.Empresa"/> (DEC-212), solo de su sucursal (BR-CORE-001, BR-CORE-002); el permiso y la existencia de la entidad los comprueba quien llama.
/// </summary>
public interface IArchivosVinculados
{
    /// <returns>
    /// De los identificadores pedidos, los que existen y están vinculados a la entidad, una sola vez cada uno, del más antiguo al más nuevo.
    /// Uno que no existe, que es de otra entidad o empresa, de otra sucursal si la entidad es de sucursal o no está declarada, o que no tiene vínculo, no aparece.
    /// </returns>
    Task<IReadOnlyList<ArchivoVinculado>> ObtenerAsync(string entidad, Guid entidadId, IReadOnlyCollection<Guid> archivoIds, CancellationToken cancelacion);
}
