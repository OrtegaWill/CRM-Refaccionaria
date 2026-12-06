using System.Text;
using System.Text.RegularExpressions;

namespace Plataforma.Pruebas.Arquitectura.Reglas;

/// <summary>
/// Tablas de solo inserción (BR-INV-001, BR-CORE-003). En vez de buscar lo prohibido, la regla mira toda sentencia que nombra la tabla, ya normalizada: los textos partidos con
/// <c>+</c> se unen y los comentarios se descartan. En el código, esa sentencia solo puede empezar con SELECT (o WITH) o ser un INSERT sin ON DUPLICATE KEY, REPLACE, UPDATE (salvo
/// FOR UPDATE), DELETE, TRUNCATE, ALTER ni DROP; cualquier otra falla. Un texto que es solo el nombre de la tabla (una constante) cuenta como mención y no es una sentencia: falla, porque
/// con él se armaría un UPDATE que esta regla no vería. En un guion <c>.sql</c> solo se admiten CREATE TABLE, índices y llaves.
/// <b>Esta regla no es la garantía:</b> un prefijo armado en tiempo de ejecución la esquiva. La garantía real es por privilegios de la cuenta de la aplicación (cola 4v: sin UPDATE ni DELETE sobre estas tablas).
/// </summary>
public static partial class ReglasArquitectura
{
    [GeneratedRegex(@"^\s*(SELECT|WITH)\b", RegexOptions.IgnoreCase, 2000)]
    private static partial Regex EmpiezaConLectura();

    [GeneratedRegex(@"^\s*INSERT\s+(IGNORE\s+)?INTO\b", RegexOptions.IgnoreCase, 2000)]
    private static partial Regex EmpiezaConInsercion();

    [GeneratedRegex(@"\bFOR\s+UPDATE\b", RegexOptions.IgnoreCase, 2000)]
    private static partial Regex ParaActualizar();

    [GeneratedRegex(@"\b(ON\s+DUPLICATE|REPLACE|UPDATE|DELETE|TRUNCATE|ALTER|DROP)\b", RegexOptions.IgnoreCase, 2000)]
    private static partial Regex Modifica();

    [GeneratedRegex(@"^\s*CREATE\s+(TABLE|(UNIQUE\s+|FULLTEXT\s+)?INDEX)\b", RegexOptions.IgnoreCase, 2000)]
    private static partial Regex CreaTablaOIndice();

    [GeneratedRegex(@"^\s*ALTER\s+TABLE\s+`?\w+`?\s+ADD\s+(CONSTRAINT|INDEX|KEY|UNIQUE|FOREIGN\s+KEY|PRIMARY\s+KEY|FULLTEXT)\b", RegexOptions.IgnoreCase, 2000)]
    private static partial Regex AgregaLlaveOIndice();

    [GeneratedRegex(@"\b(COLUMN|DROP|MODIFY|CHANGE|RENAME)\b", RegexOptions.IgnoreCase, 2000)]
    private static partial Regex CambiaColumnas();

    /// <summary>Los textos de un archivo de código ya normalizados: los separados solo por <c>+</c> (o por coma dentro de <c>string.Concat(</c>) quedan unidos, y los comentarios no cuentan.</summary>
    public static IReadOnlyList<string> TextosNormalizados(string codigo)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        var textos = new List<string>();
        var actual = new StringBuilder();
        var hayPendiente = false;
        var puedeUnir = false;
        var enConcat = false;
        var i = 0;
        while (i < codigo.Length)
        {
            var c = codigo[i];
            if (c == '/' && i + 1 < codigo.Length && codigo[i + 1] == '/')
            {
                while (i < codigo.Length && codigo[i] != '\n')
                {
                    i++;
                }

                continue;
            }

            if (c == '/' && i + 1 < codigo.Length && codigo[i + 1] == '*')
            {
                var fin = codigo.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = fin < 0 ? codigo.Length : fin + 2;
                continue;
            }

            if (c == '\'')
            {
                i++;
                while (i < codigo.Length && codigo[i] != '\'')
                {
                    i += codigo[i] == '\\' ? 2 : 1;
                }

                i++;
                puedeUnir = false;
                continue;
            }

            if (c is '"' or '$' or '@')
            {
                var j = i;
                var verbatim = false;
                while (j < codigo.Length && codigo[j] is '$' or '@')
                {
                    verbatim |= codigo[j] == '@';
                    j++;
                }

                if (j < codigo.Length && codigo[j] == '"')
                {
                    var (texto, siguiente) = LeerTexto(codigo, j, verbatim);
                    if (!(hayPendiente && puedeUnir))
                    {
                        enConcat = codigo[..i].TrimEnd().EndsWith("Concat(", StringComparison.Ordinal);
                    }

                    if (hayPendiente && puedeUnir)
                    {
                        actual.Append(texto);
                    }
                    else
                    {
                        if (hayPendiente)
                        {
                            textos.Add(actual.ToString());
                        }

                        actual.Clear().Append(texto);
                        hayPendiente = true;
                    }

                    puedeUnir = false;
                    i = siguiente;
                    // Solo espacios y un «+» entre dos textos los une.
                    var k = i;
                    while (k < codigo.Length && char.IsWhiteSpace(codigo[k]))
                    {
                        k++;
                    }

                    if (k < codigo.Length && (codigo[k] == '+' || (enConcat && codigo[k] == ',')))
                    {
                        k++;
                        while (k < codigo.Length && char.IsWhiteSpace(codigo[k]))
                        {
                            k++;
                        }

                        if (k < codigo.Length && (codigo[k] is '"' or '$' or '@'))
                        {
                            puedeUnir = true;
                            i = k;
                        }
                    }

                    continue;
                }
            }

            i++;
        }

        if (hayPendiente)
        {
            textos.Add(actual.ToString());
        }

        return textos;
    }

    private static (string Texto, int Siguiente) LeerTexto(string codigo, int comillaInicial, bool verbatim)
    {
        if (codigo.AsSpan(comillaInicial).StartsWith("\"\"\"", StringComparison.Ordinal))
        {
            var fin = codigo.IndexOf("\"\"\"", comillaInicial + 3, StringComparison.Ordinal);
            fin = fin < 0 ? codigo.Length : fin;
            return (codigo[(comillaInicial + 3)..fin], Math.Min(codigo.Length, fin + 3));
        }

        var sb = new StringBuilder();
        var i = comillaInicial + 1;
        while (i < codigo.Length)
        {
            var c = codigo[i];
            if (verbatim && c == '"' && i + 1 < codigo.Length && codigo[i + 1] == '"')
            {
                sb.Append('"');
                i += 2;
                continue;
            }

            if (!verbatim && c == '\\' && i + 1 < codigo.Length)
            {
                sb.Append(codigo[i + 1]);
                i += 2;
                continue;
            }

            if (c == '"')
            {
                return (sb.ToString(), i + 1);
            }

            sb.Append(c);
            i++;
        }

        return (sb.ToString(), i);
    }

    private static bool NombraTabla(string texto, string tabla) =>
        Regex.IsMatch(texto, $@"(?<![A-Za-z0-9_]){Regex.Escape(tabla)}(?![A-Za-z0-9_])", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));

    /// <summary>¿Es <paramref name="sentencia"/> una lectura o una inserción simple? Es lo único que una tabla de solo inserción admite en el código.</summary>
    public static bool EsLecturaOInsercion(string sentencia)
    {
        ArgumentNullException.ThrowIfNull(sentencia);
        var sinBloqueo = ParaActualizar().Replace(sentencia, string.Empty);
        if (EmpiezaConLectura().IsMatch(sinBloqueo))
        {
            return !Modifica().IsMatch(sinBloqueo);
        }

        return EmpiezaConInsercion().IsMatch(sinBloqueo) && !Modifica().IsMatch(sinBloqueo);
    }

    /// <summary>Cada texto del código que nombra <paramref name="tabla"/> debe ser una sentencia de lectura o de inserción simple; una constante solo con el nombre falla.</summary>
    public static IReadOnlyList<string> SentenciasNoAdmitidasEnCodigo(string tabla, string codigo)
    {
        var violaciones = new List<string>();
        foreach (var texto in TextosNormalizados(codigo).Where(t => NombraTabla(t, tabla)))
        {
            var resumen = texto.Length > 90 ? texto[..90] + "…" : texto;
            if (texto.Trim().Trim('`').Equals(tabla, StringComparison.OrdinalIgnoreCase))
            {
                violaciones.Add($"el nombre de la tabla va solo en un texto (constante): '{resumen}'. Escriba la sentencia completa.");
            }
            else if (!EsLecturaOInsercion(texto))
            {
                violaciones.Add($"sentencia no admitida sobre {tabla}: '{resumen.Replace('\n', ' ')}'");
            }
        }

        return violaciones;
    }

    /// <summary>En un guion <c>.sql</c>, toda sentencia que nombra <paramref name="tabla"/> es un CREATE TABLE, un índice o una llave.</summary>
    public static IReadOnlyList<string> SentenciasNoAdmitidasEnGuion(string tabla, string guion, string? nombreDelGuion = null)
    {
        ArgumentNullException.ThrowIfNull(guion);
        var sinComentarios = Regex.Replace(Regex.Replace(guion, @"/\*.*?\*/", " ", RegexOptions.Singleline, TimeSpan.FromSeconds(2)), @"--[^\n]*", " ", RegexOptions.None, TimeSpan.FromSeconds(2));
        var violaciones = new List<string>();
        foreach (var sentencia in sinComentarios.Split(';').Where(s => NombraTabla(s, tabla)))
        {
            var admitida = EsLaExcepcionDeReserva(tabla, nombreDelGuion, sentencia) || CreaTablaOIndice().IsMatch(sentencia) || (AgregaLlaveOIndice().IsMatch(sentencia) && !CambiaColumnas().IsMatch(sentencia));
            if (!admitida)
            {
                var resumen = Regex.Replace(sentencia.Trim(), @"\s+", " ");
                violaciones.Add($"sentencia no admitida sobre {tabla} en un guion: '{(resumen.Length > 90 ? resumen[..90] + "…" : resumen)}'");
            }
        }

        return violaciones;
    }

    /// <summary>Guion de la única excepción de columna sobre <c>inv_movimiento</c> (IT-386, H-37).</summary>
    public const string GuionDeReservaEnElMovimiento = "0005_reserva_en_el_movimiento.sql";

    private const string SentenciaDeReservaEnElMovimiento =
        "ALTER TABLE inv_movimiento ADD COLUMN reserva_id BINARY(16) NULL AFTER compensa_a_id, ADD INDEX ix_inv_movimiento_reserva_id (reserva_id), "
        + "ADD CONSTRAINT fk_inv_movimiento_reserva_id FOREIGN KEY (reserva_id) REFERENCES inv_reserva (id)";

    /// <summary>
    /// Excepción mínima a BR-INV-001: solo esa sentencia exacta (columna nula de reserva, su índice y su llave), solo en ese guion y solo sobre <c>inv_movimiento</c>. Cualquier otro
    /// ALTER, columna, nulabilidad o nombre sigue rechazado.
    /// </summary>
    private static bool EsLaExcepcionDeReserva(string tabla, string? nombreDelGuion, string sentencia) =>
        tabla == "inv_movimiento" && nombreDelGuion == GuionDeReservaEnElMovimiento
        && string.Equals(Regex.Replace(sentencia.Trim(), @"\s+", " "), SentenciaDeReservaEnElMovimiento, StringComparison.Ordinal);
}
