using System.Text;

namespace Plataforma.Compartido;

/// <summary>
/// Texto para comparar sin acentos ni mayúsculas (búsqueda de terceros y detección de nombres parecidos). No usa la normalización de
/// Unicode: con <c>InvariantGlobalization</c> no descompone los acentos, así que se sustituyen a mano las letras del español.
/// </summary>
public static class TextoDeBusqueda
{
    private const string ConAcento = "áéíóúüñÁÉÍÓÚÜÑàèìòùâêîôûäëïöÀÈÌÒÙÂÊÎÔÛÄËÏÖ";
    private const string SinAcento = "aeiouunAEIOUUNaeiouaeiouaeiouAEIOUAEIOUAEIO";

    /// <summary>Minúsculas, sin acentos, con espacios colapsados y sin los de los extremos.</summary>
    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        var resultado = new StringBuilder(texto.Length);
        var espacioPendiente = false;
        foreach (var c in texto)
        {
            if (char.IsWhiteSpace(c))
            {
                espacioPendiente = resultado.Length > 0;
                continue;
            }

            if (espacioPendiente)
            {
                resultado.Append(' ');
                espacioPendiente = false;
            }

            var i = ConAcento.IndexOf(c, StringComparison.Ordinal);
            resultado.Append(char.ToLowerInvariant(i < 0 ? c : SinAcento[i]));
        }

        return resultado.ToString();
    }

    /// <summary>
    /// Verdadero si los dos textos, ya normalizados, son iguales o difieren en una sola letra (una inserción, una baja o un cambio).
    /// Es el criterio de «nombre parecido» de SPEC-TER-001 §12, pregunta 3.
    /// </summary>
    public static bool DiferenAComoMucho1(string a, string b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (Math.Abs(a.Length - b.Length) > 1)
        {
            return false;
        }

        if (a.Length > b.Length)
        {
            (a, b) = (b, a);
        }

        var i = 0;
        while (i < a.Length && a[i] == b[i])
        {
            i++;
        }

        if (i == a.Length)
        {
            return true; // iguales, o b tiene una letra más al final
        }

        return a.Length == b.Length
            ? string.CompareOrdinal(a, i + 1, b, i + 1, a.Length - i - 1) == 0
            : string.CompareOrdinal(a, i, b, i + 1, a.Length - i) == 0;
    }
}
