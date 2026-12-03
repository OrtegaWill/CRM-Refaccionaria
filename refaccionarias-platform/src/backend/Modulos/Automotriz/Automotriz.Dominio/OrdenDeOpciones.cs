namespace Plataforma.Automotriz.Dominio;

/// <summary>Cómo se relaciona un número encontrado por una referencia cruzada con el número buscado (SPEC-AUT-001 §5.1, «Referencia cruzada»).</summary>
public static class RelacionesDeCruce
{
    public const string Equivalente = "equivalente";

    /// <summary>El número encontrado sustituye al buscado: el buscado es el viejo (BR-AUT-004).</summary>
    public const string SustituyeA = "sustituyeA";

    /// <summary>El número encontrado es el viejo y el buscado lo sustituye. Se encuentra como referencia, pero nunca se ofrece como sustituto.</summary>
    public const string SustituidoPor = "sustituidoPor";

    /// <summary>
    /// La relación del extremo encontrado respecto del buscado. Una equivalencia vale en los dos sentidos; en una sustitución <c>origenADestino</c> el destino
    /// sustituye al origen y solo en ese sentido hay un sustituto (BR-AUT-004). Una sustitución bidireccional se trata como equivalencia.
    /// </summary>
    public static string Desde(string tipo, string direccion, bool buscadoEsOrigen)
    {
        if (tipo == CatalogosDeAutomotriz.TipoSustitucion && direccion == "origenADestino")
        {
            return buscadoEsOrigen ? SustituyeA : SustituidoPor;
        }

        return Equivalente;
    }
}

/// <summary>Un resultado listo para ordenar. Con <see cref="Compatibilidad"/> nula no hay vehículo en contexto y ese criterio no cuenta.</summary>
public sealed record ClaveDeOrden(string? Compatibilidad, bool? ConExistencia, int Nivel, string TipoOpcion, string Codigo, Guid Id);

/// <summary>
/// El orden total y estable de los resultados (DEC-127 puntos 7 y 8; SPEC-AUT-001 §5.1 y precisión 9 de DEC-130): compatibilidad con el vehículo, lo que hay en
/// existencia antes que lo que no (si la existencia se conoce), nivel de coincidencia, original, equivalente y genérica, código y por último el identificador.
/// </summary>
public sealed class OrdenDeOpciones : IComparer<ClaveDeOrden>
{
    public static readonly OrdenDeOpciones Instancia = new();

    public static int RangoDeCompatibilidad(string? c) => c switch { "aplica" => 0, "verificar" => 1, "sinAplicacion" => 2, _ => 3 };

    public static int RangoDeOpcion(string o) => o switch { "original" => 0, "equivalente" => 1, "generica" => 2, _ => 3 };

    public int Compare(ClaveDeOrden? x, ClaveDeOrden? y)
    {
        if (x is null || y is null)
        {
            return (x is null ? 0 : 1) - (y is null ? 0 : 1);
        }

        var r = RangoDeCompatibilidad(x.Compatibilidad).CompareTo(RangoDeCompatibilidad(y.Compatibilidad));
        if (r != 0)
        {
            return r;
        }

        r = (x.ConExistencia == true ? 0 : 1).CompareTo(y.ConExistencia == true ? 0 : 1);
        if (r != 0)
        {
            return r;
        }

        r = x.Nivel.CompareTo(y.Nivel);
        if (r != 0)
        {
            return r;
        }

        r = RangoDeOpcion(x.TipoOpcion).CompareTo(RangoDeOpcion(y.TipoOpcion));
        if (r != 0)
        {
            return r;
        }

        r = string.CompareOrdinal(x.Codigo, y.Codigo);
        return r != 0 ? r : x.Id.CompareTo(y.Id);
    }
}
