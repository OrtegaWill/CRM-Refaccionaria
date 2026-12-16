namespace Plataforma.Core.Contratos;

/// <summary>Cuántas filas aparecen, cambian o desaparecen en una sección frente a la última versión publicada (política de precios, E4; IT-688).</summary>
public sealed record ResumenDeDiferencias(int Altas, int Cambios, int Bajas);

/// <summary>
/// Lo que una sección dice de su bloque del borrador frente al publicado: su nombre (el campo <c>seccion</c> del bloque), el resumen y, si la sección lo
/// sabe dar, el detalle que el portal muestra bajo una llave con ese nombre (por ejemplo <c>cat</c>). Nulo el detalle: solo resumen.
/// </summary>
public sealed record DiferenciasDeSeccion(string Seccion, ResumenDeDiferencias Resumen, object? Detalle = null);

/// <summary>
/// Cómo se pide la comparación: si quien pregunta ve el costo (sin <see cref="IDiferenciasDeSeccion.PermisoDeCosto"/>, ningún costo sale, ni en el detalle ni
/// en el conteo) y la página de las listas largas, ya acotada por la ruta (con tope).
/// </summary>
public sealed record ConsultaDeDiferencias(bool VeCosto, int Pagina, int Tamano);

/// <summary>
/// Comparación con detalle de una sección de versión (enmienda de la política de precios E4, DEC-282; IT-688). Es opcional: SYN la usa si la sección la
/// registra y, si no, compara su bloque con un respaldo genérico (altas, cambios y bajas por <c>id</c> en cada lista). Solo lee: no escribe ni consume número.
/// </summary>
public interface IDiferenciasDeSeccion
{
    /// <summary>El ámbito de versión de la sección, el mismo de su <see cref="ISeccionDeVersion"/>.</summary>
    string Ambito { get; }

    /// <summary>El permiso que deja ver los costos de la sección, o nulo si no tiene costos. SYN lo evalúa con alcance de empresa y pasa el resultado.</summary>
    string? PermisoDeCosto { get; }

    /// <summary>
    /// Compara el bloque del borrador con el de la última versión publicada (nulo si no hay ninguna o no traía esta sección). Devuelve nulo si el bloque
    /// no es de esta sección: SYN lo compara entonces con otra o con el respaldo genérico.
    /// </summary>
    Task<DiferenciasDeSeccion?> CompararAsync(BloqueDeVersion? publicado, BloqueDeVersion borrador, ConsultaDeDiferencias consulta, CancellationToken cancelacion);
}
