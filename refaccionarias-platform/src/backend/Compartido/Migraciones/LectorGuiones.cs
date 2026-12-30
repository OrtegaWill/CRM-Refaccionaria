using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Plataforma.Compartido.Migraciones;

public sealed class MigracionInvalidaException(string mensaje) : Exception(mensaje);

/// <summary>Una migración aplicada y luego modificada: el arranque se detiene (estrategia-migraciones §2, regla 5).</summary>
public sealed class MigracionModificadaException(string mensaje) : Exception(mensaje);

/// <summary>Un guion SQL numerado de un módulo. <c>Repetible</c>: su adjunto, si lo tiene.</summary>
public sealed record GuionMigracion(int Orden, string Nombre, string Archivo, string Contenido, string Huella, AdjuntoRepetible? Repetible = null);

/// <summary>
/// El adjunto <c>NNNN_nombre.repetible</c> de un guion ya publicado (IT-1305): si el guion está pendiente, el ejecutor corre este contenido en su lugar.
/// <c>HuellaSustituida</c> es la del guion para el que se escribió.
/// </summary>
public sealed record AdjuntoRepetible(string Archivo, string Contenido, string HuellaSustituida);

/// <summary>
/// Lee los guiones <c>NNNN_nombre.sql</c> de una carpeta, cada uno con su adjunto <c>.repetible</c> si lo tiene. Lo demás (por ejemplo LEEME.md) se ignora.
/// </summary>
public static partial class LectorGuiones
{
    [GeneratedRegex(@"^(?<orden>\d{4})_(?<nombre>[a-z0-9][a-z0-9_]*)\.sql$")]
    private static partial Regex FormatoArchivo();

    private const string Extension = ".repetible";

    [GeneratedRegex(@"\A-- sustituye: (?<huella>[0-9a-f]{64})\r?\n", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex LineaSustituye();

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

        AgregarAdjuntos(carpeta, guiones);
        return [.. guiones.OrderBy(g => g.Orden)];
    }

    /// <summary>
    /// Une cada adjunto con su guion. Un adjunto que no se puede usar detiene la lectura: ignorarlo dejaría correr el guion sin protección. Que la huella declarada sea la del
    /// guion lo comprueba el ejecutor, y solo si está pendiente.
    /// </summary>
    private static void AgregarAdjuntos(string carpeta, List<GuionMigracion> guiones)
    {
        var modulo = Path.GetFileName(Path.TrimEndingDirectorySeparator(carpeta));

        // Se buscan por contener la extensión, sin distinguir mayúsculas, para no pasar por alto «.Repetible», «.repetibles» o «.repetible.sql».
        foreach (var ruta in Directory.EnumerateFiles(carpeta).Where(r => Path.GetFileName(r).Contains(Extension, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
        {
            var archivo = Path.GetFileName(ruta);
            var indice = guiones.FindIndex(g => string.Equals(Path.ChangeExtension(g.Archivo, Extension), archivo, StringComparison.Ordinal));
            if (indice < 0)
            {
                throw new MigracionInvalidaException(
                    $"Módulo '{modulo}': el adjunto {archivo} no tiene su guion. Se llama igual que el guion, con la extensión {Extension} en lugar de .sql.");
            }

            var contenido = File.ReadAllText(ruta, Encoding.UTF8);
            var sustituye = LineaSustituye().Match(contenido);
            if (!sustituye.Success)
            {
                throw new MigracionInvalidaException(
                    $"Módulo '{modulo}': el adjunto {archivo} no dice a qué guion sustituye. Su primera línea es «-- sustituye: » y la huella SHA-256 completa del guion.");
            }

            if (ComprobacionDeHuerfanas.Leer(modulo, guiones[indice] with { Archivo = archivo, Contenido = contenido }).Count == 0)
            {
                throw new MigracionInvalidaException($"Módulo '{modulo}': el adjunto {archivo} no declara ninguna relación por comprobar («-- huerfanas: …»).");
            }

            guiones[indice] = guiones[indice] with { Repetible = new AdjuntoRepetible(archivo, contenido, sustituye.Groups["huella"].Value) };
        }
    }

    /// <summary>SHA-256 del contenido con saltos de línea normalizados, para que no dependa del sistema operativo.</summary>
    public static string Huella(string contenido)
    {
        var normalizado = contenido.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizado)));
    }
}
