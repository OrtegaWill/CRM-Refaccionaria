using System.Globalization;
using System.Text.RegularExpressions;

namespace Plataforma.Herramientas.CatalogosSat;

/// <summary>La línea de comandos: <c>catalogos-sat &lt;catCFDI.xls&gt; &lt;salida.zip&gt; [--publicado AAAA-MM-DD]</c>. Sin la fecha, se toma del nombre del archivo del SAT (<c>…_AAAAMMDD.xls</c>).</summary>
public static partial class Conversion
{
    private const string Uso = "Uso: catalogos-sat <catCFDI.xls> <salida.zip> [--publicado AAAA-MM-DD]";

    public static int Ejecutar(IReadOnlyList<string> argumentos, TextWriter salida, TextWriter errores)
    {
        ArgumentNullException.ThrowIfNull(argumentos);
        ArgumentNullException.ThrowIfNull(salida);
        ArgumentNullException.ThrowIfNull(errores);
        if (argumentos.Count is not (2 or 4) || (argumentos.Count == 4 && argumentos[2] != "--publicado"))
        {
            errores.WriteLine(Uso);
            return 2;
        }

        var origen = argumentos[0];
        var destino = argumentos[1];
        var delNombre = FechaEnElNombre().Match(Path.GetFileName(origen));
        var (texto, formato) = argumentos.Count == 4 ? (argumentos[3], "yyyy-MM-dd") : (delNombre.Groups[1].Value, "yyyyMMdd");
        if (!DateOnly.TryParseExact(texto, formato, CultureInfo.InvariantCulture, DateTimeStyles.None, out var publicado))
        {
            errores.WriteLine("Falta la fecha de publicación: el nombre no la trae. " + Uso);
            return 2;
        }

        if (!File.Exists(origen))
        {
            errores.WriteLine("No existe el archivo: " + origen);
            return 1;
        }

        try
        {
            using var memoria = new MemoryStream();
            IReadOnlyDictionary<string, int> filas;
            using (var entrada = File.OpenRead(origen))
            {
                filas = ConversorDeCatalogos.Convertir(entrada, Path.GetFileName(origen), publicado, memoria);
            }

            // Solo se escribe la salida si la conversión terminó: nunca queda un ZIP a medias.
            File.WriteAllBytes(destino, memoria.ToArray());
            foreach (var (catalogo, cuantas) in filas)
            {
                salida.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{catalogo}: {cuantas}"));
            }

            salida.WriteLine("ZIP de catálogos: " + destino);
            return 0;
        }
        catch (CatalogoNoConvertibleException ex)
        {
            errores.WriteLine("No se convirtió: " + ex.Message);
            return 1;
        }
    }

    [GeneratedRegex(@"_(\d{8})\.xls$", RegexOptions.IgnoreCase)]
    private static partial Regex FechaEnElNombre();
}
