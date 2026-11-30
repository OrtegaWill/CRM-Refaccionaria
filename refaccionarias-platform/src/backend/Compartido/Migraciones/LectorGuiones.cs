using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Plataforma.Compartido.Migraciones;

public sealed class MigracionInvalidaException(string mensaje) : Exception(mensaje);

/// <summary>Una migración aplicada y luego modificada: el arranque se detiene (estrategia-migraciones §2, regla 5).</summary>
public sealed class MigracionModificadaException(string mensaje) : Exception(mensaje);

/// <summary>Un guion SQL numerado de un módulo.</summary>
public sealed record GuionMigracion(int Orden, string Nombre, string Archivo, string Contenido, string Huella);

/// <summary>Lee los guiones <c>NNNN_nombre.sql</c> de una carpeta. Lo que no es <c>.sql</c> (por ejemplo LEEME.md) se ignora.</summary>
public static partial class LectorGuiones
{
    [GeneratedRegex(@"^(?<orden>\d{4})_(?<nombre>[a-z0-9][a-z0-9_]*)\.sql$")]
    private static partial Regex FormatoArchivo();

    public static IReadOnlyList<GuionMigracion> Leer(string carpeta)
    {
        if (!Directory.Exists(carpeta))
        {
            return [];
        }

        var guiones = new List<GuionMigracion>();
        foreach (var ruta in Directory.EnumerateFiles(carpeta, "*.sql"))
        {
            var archivo = Path.GetFileName(ruta);
            var coincidencia = FormatoArchivo().Match(archivo);
            if (!coincidencia.Success)
            {
                throw new MigracionInvalidaException(
                    $"El guion '{archivo}' no sigue la convención NNNN_nombre_en_minusculas.sql.");
            }

            var contenido = File.ReadAllText(ruta, Encoding.UTF8);
            guiones.Add(new GuionMigracion(
                int.Parse(coincidencia.Groups["orden"].Value, System.Globalization.CultureInfo.InvariantCulture),
                coincidencia.Groups["nombre"].Value,
                archivo,
                contenido,
                Huella(contenido)));
        }

        var repetido = guiones.GroupBy(g => g.Orden).FirstOrDefault(g => g.Count() > 1);
        if (repetido is not null)
        {
            throw new MigracionInvalidaException(
                $"El número {repetido.Key:D4} está en más de un guion: {string.Join(", ", repetido.Select(g => g.Archivo))}.");
        }

        return [.. guiones.OrderBy(g => g.Orden)];
    }

    /// <summary>SHA-256 del contenido con saltos de línea normalizados, para que no dependa del sistema operativo.</summary>
    public static string Huella(string contenido)
    {
        var normalizado = contenido.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizado)));
    }
}
