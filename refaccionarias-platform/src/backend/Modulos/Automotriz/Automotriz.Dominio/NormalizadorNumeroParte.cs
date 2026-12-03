namespace Plataforma.Automotriz.Dominio;

/// <summary>
/// Regla de normalización de una marca de parte (BR-AUT-003): hoy, si los ceros a la izquierda no cuentan. Las marcas que la llevan las dicta el cliente;
/// el código no trae ninguna.
/// </summary>
public sealed record ReglaDeMarca(string MarcaParte, bool QuitarCerosIzquierda);

/// <summary>
/// La única función que normaliza números de parte (SPEC-AUT-001 §6.1; BR-AUT-003). Mayúsculas, sin espacios, guiones ni signos, y los ceros decorativos solo
/// si la marca de la parte lo dice. La base guarda el resultado junto al original y la comparación es binaria: nadie más normaliza por su cuenta. Es pura:
/// el mismo texto da siempre el mismo resultado, sin depender de la cultura del servidor.
/// </summary>
public static class NormalizadorNumeroParte
{
    /// <summary>Largo máximo de un número, original y normalizado (las columnas son <c>VARCHAR(100)</c>).</summary>
    public const int LongitudMaxima = 100;

    /// <summary>
    /// El número normalizado, o la cadena vacía si no queda ningún carácter (el llamador responde <c>aut.numero.vacio</c>). Si la regla quita ceros y el
    /// número es solo ceros, se conserva (quitarlos dejaría el número vacío y juntaría piezas distintas).
    /// </summary>
    public static string Normalizar(string? numero, ReglaDeMarca? regla = null)
    {
        if (string.IsNullOrEmpty(numero))
        {
            return string.Empty;
        }

        var construido = new System.Text.StringBuilder(numero.Length);
        foreach (var c in numero)
        {
            if (char.IsLetterOrDigit(c))
            {
                _ = construido.Append(char.ToUpperInvariant(c));
            }
        }

        var baseNormalizada = construido.ToString();
        if (regla is { QuitarCerosIzquierda: true })
        {
            var sinCeros = baseNormalizada.TrimStart('0');
            return sinCeros.Length == 0 ? baseNormalizada : sinCeros;
        }

        return baseNormalizada;
    }

    /// <summary>
    /// Lo que se busca cuando quien escribe no dice la marca: la forma base y las variantes que producen las reglas de marca que cambian el resultado,
    /// sin repetidos y en ese orden. Vacío si el texto no deja ningún carácter.
    /// </summary>
    public static IReadOnlyList<string> Variantes(string? entrada, IEnumerable<ReglaDeMarca> reglas)
    {
        ArgumentNullException.ThrowIfNull(reglas);
        var baseNormalizada = Normalizar(entrada);
        if (baseNormalizada.Length == 0)
        {
            return [];
        }

        var resultado = new List<string> { baseNormalizada };
        foreach (var regla in reglas)
        {
            var variante = Normalizar(entrada, regla);
            if (variante.Length > 0 && !resultado.Contains(variante, StringComparer.Ordinal))
            {
                resultado.Add(variante);
            }
        }

        return resultado;
    }
}
