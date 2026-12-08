using System.Globalization;
using System.Text;

namespace Plataforma.Herramientas.AsignacionFiscal;

public sealed record Producto(string Codigo, string Nombre, string Familia, string Tipo, string Unidad);

public sealed record GrupoFamilia(string Clave, string Nombre, bool Inferida, IReadOnlyList<Producto> Productos)
{
    public int Cantidad => Productos.Count;
}

public static class Texto
{
    private const string ConAcento = "áàâäãéèêëíìîïóòôöõúùûüçñ";
    private const string SinAcento = "aaaaaeeeeiiiiooooouuuucn";

    /// <summary>
    /// Minúsculas, sin acentos y con espacios colapsados: la forma en que se comparan las familias. La tabla de acentos es propia (no depende de ICU,
    /// que no existe con la globalización invariante).
    /// </summary>
    public static string Normalizar(string valor)
    {
        var sb = new StringBuilder(valor.Length);
        var espacio = false;
        foreach (var original in valor)
        {
            if (char.IsWhiteSpace(original))
            {
                espacio = sb.Length > 0;
                continue;
            }

            if (CharUnicodeInfo.GetUnicodeCategory(original) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (espacio)
            {
                sb.Append(' ');
                espacio = false;
            }

            var c = char.ToLowerInvariant(original);
            var i = ConAcento.IndexOf(c, StringComparison.Ordinal);
            sb.Append(i >= 0 ? SinAcento[i] : c);
        }

        return sb.ToString();
    }

    /// <summary>Primera palabra (letras y dígitos) ya normalizada; vacía si no hay.</summary>
    public static string PrimeraPalabra(string valor)
    {
        var normal = Normalizar(valor);
        var inicio = 0;
        while (inicio < normal.Length && !char.IsLetterOrDigit(normal[inicio]))
        {
            inicio++;
        }

        var fin = inicio;
        while (fin < normal.Length && char.IsLetterOrDigit(normal[fin]))
        {
            fin++;
        }

        return normal[inicio..fin];
    }
}

public static class LectorDeCatalogo
{
    public const string SinFamilia = "sin-familia";

    /// <summary>Catálogo real: <c>codigo,nombre</c> y, si existen, <c>familia</c>, <c>tipo</c> y <c>unidad</c>.</summary>
    public static List<Producto> Leer(TablaCsv tabla)
    {
        if (!tabla.Tiene("codigo") || !tabla.Tiene("nombre"))
        {
            throw new UsoIncorrectoException("El catálogo debe traer las columnas codigo y nombre.");
        }

        return tabla.Filas
            .Select(f => new Producto(tabla.Valor(f, "codigo"), tabla.Valor(f, "nombre"), tabla.Valor(f, "familia"), tabla.Valor(f, "tipo"), tabla.Valor(f, "unidad")))
            .ToList();
    }
}

public static class Agrupador
{
    /// <summary>Llave de la familia: la columna <c>familia</c> si viene; si no, la primera palabra del nombre (inferida).</summary>
    public static (string Clave, string Nombre, bool Inferida) FamiliaDe(Producto p)
    {
        if (p.Familia.Length > 0)
        {
            var clave = Texto.Normalizar(p.Familia);
            return (clave, p.Familia, false);
        }

        var palabra = Texto.PrimeraPalabra(p.Nombre);
        return palabra.Length > 0 ? (palabra, palabra, true) : (LectorDeCatalogo.SinFamilia, LectorDeCatalogo.SinFamilia, true);
    }

    /// <summary>Grupos por llave, de más a menos productos y, a igual cantidad, por llave; los productos conservan el orden del catálogo.</summary>
    public static List<GrupoFamilia> Agrupar(IEnumerable<Producto> productos)
    {
        var porClave = new Dictionary<string, (string Nombre, bool Inferida, List<Producto> Lista)>(StringComparer.Ordinal);
        foreach (var p in productos)
        {
            var (clave, nombre, inferida) = FamiliaDe(p);
            if (porClave.TryGetValue(clave, out var g))
            {
                g.Lista.Add(p);
                porClave[clave] = (g.Nombre, g.Inferida || inferida, g.Lista);
            }
            else
            {
                porClave[clave] = (nombre, inferida, [p]);
            }
        }

        return porClave
            .OrderByDescending(kv => kv.Value.Lista.Count)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => new GrupoFamilia(kv.Key, kv.Value.Nombre, kv.Value.Inferida, kv.Value.Lista))
            .ToList();
    }
}
