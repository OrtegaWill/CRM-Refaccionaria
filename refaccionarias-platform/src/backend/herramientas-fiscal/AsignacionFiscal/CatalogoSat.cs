using System.Globalization;

namespace Plataforma.Herramientas.AsignacionFiscal;

public enum MotivoProblema
{
    Hueco,
    Formato,
    NoExiste,
    Vencida,
    AunNoVigente,
    TasaFueraDeLista,
    CodigoDuplicado,
    ExcepcionSinProducto,
}

/// <summary>
/// Catálogo SAT aportado por la persona como archivo (nunca se descarga ni viaja en el repositorio).
/// Formato: <c>clave,descripcion,fecha_inicio,fecha_fin</c>, fechas <c>AAAA-MM-DD</c>; fecha_fin vacía = sin fin.
/// </summary>
public sealed class CatalogoSat
{
    private readonly Dictionary<string, (DateOnly? Inicio, DateOnly? Fin)> _claves = new(StringComparer.OrdinalIgnoreCase);

    public int Cantidad => _claves.Count;

    public static CatalogoSat Cargar(string ruta, string nombre)
    {
        var tabla = LectorCsv.LeerArchivo(ruta, nombre);
        foreach (var c in new[] { "clave", "fecha_inicio", "fecha_fin" })
        {
            if (!tabla.Tiene(c))
            {
                throw new UsoIncorrectoException($"{nombre}: falta la columna {c} (formato: clave,descripcion,fecha_inicio,fecha_fin).");
            }
        }

        var catalogo = new CatalogoSat();
        for (var i = 0; i < tabla.Filas.Count; i++)
        {
            var fila = tabla.Filas[i];
            var clave = tabla.Valor(fila, "clave");
            if (clave.Length == 0)
            {
                continue;
            }

            var inicio = Fecha(tabla.Valor(fila, "fecha_inicio"), nombre, i + 2);
            var fin = Fecha(tabla.Valor(fila, "fecha_fin"), nombre, i + 2);
            if (!catalogo._claves.TryAdd(clave, (inicio, fin)))
            {
                throw new UsoIncorrectoException($"{nombre}: clave repetida en la línea {i + 2}.");
            }
        }

        return catalogo;
    }

    public static CatalogoSat DeTexto(string csv)
    {
        var tabla = LectorCsv.Leer(csv);
        var catalogo = new CatalogoSat();
        for (var i = 0; i < tabla.Filas.Count; i++)
        {
            var fila = tabla.Filas[i];
            catalogo._claves[tabla.Valor(fila, "clave")] = (Fecha(tabla.Valor(fila, "fecha_inicio"), "catálogo", i + 2), Fecha(tabla.Valor(fila, "fecha_fin"), "catálogo", i + 2));
        }

        return catalogo;
    }

    /// <summary>Null si la clave existe y está vigente en la fecha; si no, el motivo.</summary>
    public MotivoProblema? Validar(string clave, DateOnly fecha)
    {
        if (!_claves.TryGetValue(clave, out var v))
        {
            return MotivoProblema.NoExiste;
        }

        if (v.Inicio is { } inicio && fecha < inicio)
        {
            return MotivoProblema.AunNoVigente;
        }

        return v.Fin is { } fin && fecha > fin ? MotivoProblema.Vencida : null;
    }

    private static DateOnly? Fecha(string valor, string nombre, int linea)
    {
        if (valor.Length == 0)
        {
            return null;
        }

        return DateOnly.TryParseExact(valor, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
            ? f
            : throw new UsoIncorrectoException($"{nombre}: fecha con formato inválido en la línea {linea} (se espera AAAA-MM-DD).");
    }
}

public static class ValidadorFiscal
{
    public static readonly IReadOnlyList<string> TasasPermitidas = ["16", "0", "exento"];

    /// <summary>Tasa en su forma canónica (<c>16</c>, <c>0</c>, <c>exento</c>) o null si no está en la lista.</summary>
    public static string? NormalizarTasa(string valor)
    {
        var t = valor.Trim();
        return TasasPermitidas.FirstOrDefault(p => string.Equals(p, t, StringComparison.OrdinalIgnoreCase));
    }

    public static MotivoProblema? ValidarClaveProducto(string clave, CatalogoSat? catalogo, DateOnly fecha)
    {
        if (clave.Length != 8 || !clave.All(c => c is >= '0' and <= '9'))
        {
            return MotivoProblema.Formato;
        }

        return catalogo?.Validar(clave, fecha);
    }

    public static MotivoProblema? ValidarClaveUnidad(string clave, CatalogoSat? catalogo, DateOnly fecha)
    {
        if (clave.Length is < 2 or > 3 || !clave.All(c => c is (>= '0' and <= '9') or (>= 'A' and <= 'Z') or (>= 'a' and <= 'z')))
        {
            return MotivoProblema.Formato;
        }

        return catalogo?.Validar(clave, fecha);
    }
}
