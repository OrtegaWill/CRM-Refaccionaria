using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Plataforma.Pruebas.Arquitectura.Reglas;

/// <summary>Una excepción explícita a una regla de fronteras: el archivo (relativo a la carpeta de módulos), lo que incumple y por qué se tolera. Cada una se avisa al coordinador.</summary>
public sealed record ExcepcionDeFrontera(string Archivo, string Detalle, string Motivo);

/// <summary>
/// Fronteras de código y de datos entre módulos (IT-037, revisión ciclo 1): (g) los <c>ProjectReference</c> de cada proyecto de módulo contra la tabla de módulos y
/// (h) el SQL de un módulo no nombra tablas con el prefijo de otro módulo. Se corren sobre la carpeta real <c>src/backend/Modulos</c> y sobre carpetas armadas a propósito.
/// </summary>
public static partial class ReglasArquitectura
{
    [GeneratedRegex(@"^Plataforma\.(?<modulo>[A-Za-z]+)\.(?<capa>Contratos|Dominio|Aplicacion|Infraestructura|Api)\.csproj$", RegexOptions.None, 2000)]
    private static partial Regex NombreDeProyecto();

    [GeneratedRegex(@"""\s*\+\s*\$?@?""", RegexOptions.None, 2000)]
    private static partial Regex CadenasPartidas();

    [GeneratedRegex(@"^[ \t]*//.*$", RegexOptions.Multiline, 2000)]
    private static partial Regex ComentariosDeLinea();

    private static IEnumerable<string> ArchivosDe(string carpeta, string patron) =>
        Directory.EnumerateFiles(carpeta, patron, SearchOption.AllDirectories)
            .Where(a => !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                     && !a.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    private static string Relativo(string raiz, string archivo) => Path.GetRelativePath(raiz, archivo).Replace('\\', '/');

    /// <summary>(g) Un proyecto de módulo solo referencia, de otro módulo, su proyecto de contratos, y solo si la tabla de módulos lo permite (obligatoria u opcional, transitiva).</summary>
    public static ResultadoRegla ReferenciasDeProyecto(string carpetaDeModulos, IReadOnlyList<ExcepcionDeFrontera>? excepciones = null)
    {
        var permitidas = excepciones ?? [];
        var violaciones = new List<string>();
        foreach (var csproj in ArchivosDe(carpetaDeModulos, "*.csproj"))
        {
            var origen = NombreDeProyecto().Match(Path.GetFileName(csproj));
            var modulo = TablaDeModulos.Todos.FirstOrDefault(m => origen.Success && m.Nombre == origen.Groups["modulo"].Value);
            var relativo = Relativo(carpetaDeModulos, csproj);
            if (modulo is null)
            {
                violaciones.Add($"{relativo}: el nombre del proyecto no sigue Plataforma.<Modulo>.<Capa>.csproj con un módulo de la tabla.");
                continue;
            }

            var permitidos = TablaDeModulos.Permitidos(modulo);
            foreach (var referencia in XDocument.Load(csproj).Descendants("ProjectReference").Select(e => (string?)e.Attribute("Include")).Where(r => r is not null))
            {
                var destino = NombreDeProyecto().Match(Path.GetFileName(referencia!.Replace('\\', '/')));
                if (!destino.Success)
                {
                    continue; // Compartido u otro proyecto que no es de módulo.
                }

                var ajeno = TablaDeModulos.Todos.FirstOrDefault(m => m.Nombre == destino.Groups["modulo"].Value);
                if (ajeno is null || ajeno == modulo)
                {
                    continue;
                }

                var detalle = $"referencia a {Path.GetFileName(referencia)}";
                var problema = destino.Groups["capa"].Value != "Contratos"
                    ? $"{relativo}: {detalle}; de otro módulo solo se referencia Contratos."
                    : !permitidos.Contains(ajeno.Codigo) ? $"{relativo}: {detalle}; {modulo.Nombre} no puede depender de {ajeno.Nombre} según la tabla de módulos." : null;
                if (problema is not null && !permitidas.Any(e => e.Archivo == relativo && e.Detalle == detalle))
                {
                    violaciones.Add(problema);
                }
            }
        }

        return new ResultadoRegla("(g) los ProjectReference respetan la tabla de módulos", violaciones);
    }

    /// <summary>
    /// (h) El código de un módulo no nombra tablas con el prefijo de otro módulo (<c>pos_turno</c> desde VEN). Mira los textos del código aunque estén partidos con <c>+</c>
    /// o dentro de una cadena interpolada; no puede ver un prefijo armado en tiempo de ejecución. Cada módulo puede nombrar solo el suyo.
    /// </summary>
    public static ResultadoRegla SqlSinTablasAjenas(string carpetaDeModulos, IReadOnlyList<ExcepcionDeFrontera>? excepciones = null)
    {
        var permitidas = excepciones ?? [];
        var violaciones = new List<string>();
        foreach (var carpeta in Directory.EnumerateDirectories(carpetaDeModulos))
        {
            var modulo = TablaDeModulos.Todos.FirstOrDefault(m => m.Nombre == Path.GetFileName(carpeta));
            if (modulo is null)
            {
                continue;
            }

            var ajenos = string.Join('|', TablaDeModulos.Todos.Where(m => m != modulo).Select(m => m.Codigo));
            var tabla = new Regex($@"(?<![A-Za-z0-9_.])(?<prefijo>{ajenos})_[a-z0-9_]*", RegexOptions.None, TimeSpan.FromSeconds(2));
            foreach (var archivo in ArchivosDe(carpeta, "*.cs"))
            {
                var texto = CadenasPartidas().Replace(ComentariosDeLinea().Replace(File.ReadAllText(archivo), string.Empty), string.Empty);
                var relativo = Relativo(carpetaDeModulos, archivo);
                foreach (var hallazgo in tabla.Matches(texto).Select(m => m.Value).Distinct())
                {
                    if (!permitidas.Any(e => e.Archivo == relativo && e.Detalle == hallazgo))
                    {
                        violaciones.Add($"{relativo}: nombra '{hallazgo}', una tabla de otro módulo; lo ajeno se pide por su contrato.");
                    }
                }
            }
        }

        return new ResultadoRegla("(h) ningún módulo nombra en su SQL tablas de otro módulo", violaciones);
    }
}
