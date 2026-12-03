using System.Text;
using System.Xml;

namespace Plataforma.Fiscal.Dominio.Armado;

/// <summary>Limpieza de textos según el esquema (S2): espacios colapsados, sin «|», sin controles y solo caracteres que XML 1.0 admite. Un valor que excede el máximo es un error, nunca un recorte (SPEC-FIS-001 §6.1 punto 9).</summary>
public static class TextoFiscal
{
    public const int MaxDescripcion = 1000;
    public const int MaxNoIdentificacion = 100;
    public const int MaxUnidad = 20;
    public const int MaxNombre = 300;
    public const int MaxSerie = 25;
    public const int MaxFolio = 40;
    public const int MaxClave = 100;

    public static bool EstaLimpio(string? texto, int maximo) => texto is not null && string.Equals(Limpiar(texto, maximo, out _), texto, StringComparison.Ordinal);

    /// <summary>Una clave o un código: no vacío y tal que la limpieza no lo cambiaría. Su valor lo comprueba el esquema.</summary>
    public static bool EsClave(string? texto) => EstaLimpio(texto, MaxClave);

    /// <summary>Devuelve el texto limpio, o <c>null</c> y el motivo si queda vacío o excede <paramref name="maximo"/>.</summary>
    public static string? Limpiar(string? texto, int maximo, out string? motivo)
    {
        motivo = null;
        var sb = new StringBuilder();
        var espacio = false;
        var origen = texto ?? string.Empty;
        for (var i = 0; i < origen.Length; i++)
        {
            var c = origen[i];
            var par = char.IsHighSurrogate(c) && i + 1 < origen.Length && char.IsLowSurrogate(origen[i + 1]);

            // XML 1.0, producción «Char»: fuera quedan U+FFFE, U+FFFF, los sustitutos sueltos y casi todos los controles C0.
            if (!par && (c == '|' || !XmlConvert.IsXmlChar(c) || (char.IsControl(c) && !char.IsWhiteSpace(c))))
            {
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                espacio = sb.Length > 0;
                continue;
            }

            if (espacio)
            {
                sb.Append(' ');
                espacio = false;
            }

            sb.Append(c);
            if (par)
            {
                sb.Append(origen[++i]);
            }
        }

        if (sb.Length == 0)
        {
            motivo = "El texto queda vacío.";
            return null;
        }

        if (sb.Length > maximo)
        {
            motivo = $"El texto excede el máximo de {maximo} caracteres.";
            return null;
        }

        return sb.ToString();
    }
}
