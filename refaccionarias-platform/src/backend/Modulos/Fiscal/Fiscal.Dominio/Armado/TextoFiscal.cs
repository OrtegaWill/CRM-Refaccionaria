using System.Text;

namespace Plataforma.Fiscal.Dominio.Armado;

/// <summary>Limpieza de textos según el esquema (S2): espacios colapsados, sin «|» y sin controles. Un valor que excede el máximo es un error, nunca un recorte (SPEC-FIS-001 §6.1 punto 9).</summary>
public static class TextoFiscal
{
    public const int MaxDescripcion = 1000;
    public const int MaxNoIdentificacion = 100;
    public const int MaxUnidad = 20;
    public const int MaxNombre = 300;

    /// <summary>Devuelve el texto limpio, o <c>null</c> y el motivo si queda vacío o excede <paramref name="maximo"/>.</summary>
    public static string? Limpiar(string? texto, int maximo, out string? motivo)
    {
        motivo = null;
        var sb = new StringBuilder();
        var espacio = false;
        foreach (var c in texto ?? string.Empty)
        {
            if (c == '|' || (char.IsControl(c) && !char.IsWhiteSpace(c)))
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
