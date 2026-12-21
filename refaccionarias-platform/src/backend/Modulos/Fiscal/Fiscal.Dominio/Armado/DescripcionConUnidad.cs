namespace Plataforma.Fiscal.Dominio.Armado;

/// <summary>
/// Descripción del concepto de la factura con la unidad del documento (DEC-296 punto 1; SPEC-VEN-004 §5). Solo cambia el texto de <c>Descripcion</c>: ningún atributo ni nodo del SAT.
/// El formato vive en una sola constante (<see cref="Separador"/>) para cambiarlo sin tocar la lógica (P2 de IT-750).
/// </summary>
public static class DescripcionConUnidad
{
    /// <summary>Lo que va entre la descripción del producto y los datos de la unidad.</summary>
    public const string Separador = " — Unidad: ";

    /// <summary>Entre el identificador y la descripción de la unidad.</summary>
    public const string EntreDatos = ", ";

    /// <summary>
    /// Sin unidad (ni identificador ni descripción con texto) devuelve la descripción exactamente como llegó. Si el resultado pasara de <see cref="TextoFiscal.MaxDescripcion"/> se recorta
    /// la parte de la unidad, sin partir una palabra; nunca la descripción del producto.
    /// </summary>
    public static string Componer(string descripcionProducto, string? identificador, string? descripcionUnidad)
    {
        ArgumentNullException.ThrowIfNull(descripcionProducto);
        var id = identificador?.Trim() ?? string.Empty;
        var desc = descripcionUnidad?.Trim() ?? string.Empty;
        var unidad = id.Length > 0 && desc.Length > 0 ? id + EntreDatos + desc : id.Length > 0 ? id : desc;
        if (unidad.Length == 0)
        {
            return descripcionProducto;
        }

        var cabida = TextoFiscal.MaxDescripcion - descripcionProducto.Length - Separador.Length;
        if (cabida <= 0)
        {
            return descripcionProducto;
        }

        if (unidad.Length > cabida)
        {
            unidad = RecortarSinPartirPalabra(unidad, cabida);
            if (unidad.Length == 0)
            {
                return descripcionProducto;
            }
        }

        return descripcionProducto + Separador + unidad;
    }

    private static string RecortarSinPartirPalabra(string texto, int maximo)
    {
        var corte = texto[..maximo];
        if (!char.IsWhiteSpace(texto[maximo]))
        {
            var espacio = corte.LastIndexOf(' ');
            if (espacio > 0)
            {
                corte = corte[..espacio];
            }
        }

        return corte.TrimEnd(' ', ',');
    }
}
