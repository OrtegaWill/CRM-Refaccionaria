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

    [GeneratedRegex(@"^\s*[a-z][a-z0-9]*(\.[a-z][a-z0-9_-]*)+\s*$", RegexOptions.None, 2000)]
    private static partial Regex CodigoConPuntos();

    /// <summary>
    /// (h) El código de un módulo no nombra tablas con el prefijo de otro módulo (<c>pos_turno</c> desde VEN), también calificadas (<c>plataforma.pos_turno</c>), en mayúsculas, partidas con
    /// <c>+</c> o <c>string.Concat</c> o interpoladas. Un texto que es todo un código con puntos (un permiso, un evento) no cuenta. No puede ver un prefijo armado en tiempo de ejecución.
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
            var tabla = new Regex($@"(?<![A-Za-z0-9_])(?<prefijo>{ajenos})_[a-z0-9_]*", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));
            foreach (var archivo in ArchivosDe(carpeta, "*.cs"))
            {
                var relativo = Relativo(carpetaDeModulos, archivo);
                var hallazgos = TextosNormalizados(File.ReadAllText(archivo))
                    .Where(t => !CodigoConPuntos().IsMatch(t))
                    .SelectMany(t => tabla.Matches(t).Select(m => m.Value.ToLowerInvariant()))
                    .Distinct();
                foreach (var hallazgo in hallazgos.Where(h => !permitidas.Any(e => e.Archivo == relativo && e.Detalle == h)))
                {
                    violaciones.Add($"{relativo}: nombra '{hallazgo}', una tabla de otro módulo; lo ajeno se pide por su contrato.");
                }
            }
        }

        return new ResultadoRegla("(h) ningún módulo nombra en su SQL tablas de otro módulo", violaciones);
    }

    [GeneratedRegex(@"^Plataforma\.(?<modulo>[A-Za-z]+)(\.(?<capa>[A-Za-z]+))?", RegexOptions.None, 2000)]
    private static partial Regex NombreDeEspacio();

    /// <summary>
    /// (i) Reflexión por cadena: un archivo que usa <c>Type.GetType</c>, <c>Assembly.Load</c> o <c>Activator</c> con un texto <c>"Plataforma.&lt;OtroModulo&gt;.…"</c> esquiva las reglas de
    /// referencias. Solo se admite el proyecto de contratos de un módulo permitido por la tabla.
    /// </summary>
    public static ResultadoRegla ReflexionPorCadena(string carpetaDeModulos, IReadOnlyList<ExcepcionDeFrontera>? excepciones = null)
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

            var permitidos = TablaDeModulos.Permitidos(modulo);
            foreach (var archivo in ArchivosDe(carpeta, "*.cs"))
            {
                var textos = TextosNormalizados(File.ReadAllText(archivo));
                var usaReflexion = File.ReadAllText(archivo) is var codigo
                    && (codigo.Contains("Type.GetType", StringComparison.Ordinal) || codigo.Contains("Assembly.Load", StringComparison.Ordinal) || codigo.Contains("Activator.", StringComparison.Ordinal));
                if (!usaReflexion)
                {
                    continue;
                }

                var relativo = Relativo(carpetaDeModulos, archivo);
                foreach (var texto in textos)
                {
                    var m = NombreDeEspacio().Match(texto.Trim());
                    var ajeno = m.Success ? TablaDeModulos.Todos.FirstOrDefault(x => x.Nombre == m.Groups["modulo"].Value) : null;
                    if (ajeno is null || ajeno == modulo)
                    {
                        continue;
                    }

                    var detalle = texto.Trim();
                    var problema = m.Groups["capa"].Value != "Contratos"
                        ? $"{relativo}: reflexión por cadena hacia '{detalle}'; de otro módulo solo se carga Contratos."
                        : !permitidos.Contains(ajeno.Codigo) ? $"{relativo}: reflexión por cadena hacia '{detalle}'; {modulo.Nombre} no puede depender de {ajeno.Nombre}." : null;
                    if (problema is not null && !permitidas.Any(e => e.Archivo == relativo && e.Detalle == detalle))
                    {
                        violaciones.Add(problema);
                    }
                }
            }
        }

        return new ResultadoRegla("(i) ninguna reflexión por cadena hacia otro módulo", violaciones);
    }

    [GeneratedRegex(@"\b(?:CREATE\s+TABLE(?:\s+IF\s+NOT\s+EXISTS)?|ALTER\s+TABLE)\s+`?(?<tabla>\w+)`?", RegexOptions.IgnoreCase, 2000)]
    private static partial Regex TablaDeLaSentencia();

    [GeneratedRegex(@"\bREFERENCES\s+`?(?<destino>\w+)`?", RegexOptions.IgnoreCase, 2000)]
    private static partial Regex Referencia();

    /// <summary>Las llaves foráneas entre módulos que <c>modelo-logico.md</c> §8 permite: (origen, destino); el origen es un prefijo de tabla o una tabla, y <c>*</c> es cualquiera.</summary>
    public static IReadOnlyList<(string Origen, string Destino)> ForaneasPermitidas { get; } =
    [
        ("*", "core_empresa"), ("*", "core_sucursal"), ("*", "core_usuario"),
        ("ven_", "ter_tercero"), ("com_", "ter_tercero"), ("fin_", "ter_tercero"), ("crm_", "ter_tercero"), ("tal_", "ter_tercero"),
        ("inv_", "cat_concepto"), ("ven_", "cat_concepto"), ("com_", "cat_concepto"), ("tal_", "cat_concepto"), ("aut_", "cat_concepto"),
        ("tal_orden", "ter_unidad"), ("aut_unidad_vehiculo", "ter_unidad"), ("fis_comprobante_documento", "ven_documento"),
    ];

    private static string? ModuloDeTabla(string tabla) =>
        TablaDeModulos.Todos.Select(m => m.Codigo).FirstOrDefault(c => tabla.StartsWith(c + "_", StringComparison.OrdinalIgnoreCase));

    /// <summary>(j) Una llave foránea de un guion hacia una tabla de otro módulo solo existe si <c>modelo-logico.md</c> §8 la admite («Con llave foránea: Sí»).</summary>
    public static ResultadoRegla ForaneasEntreModulos(string carpetaDeMigraciones, IReadOnlyList<ExcepcionDeFrontera>? excepciones = null)
    {
        var permitidas = excepciones ?? [];
        var violaciones = new List<string>();
        foreach (var archivo in ArchivosDe(carpetaDeMigraciones, "*.sql"))
        {
            var relativo = Relativo(carpetaDeMigraciones, archivo);
            var texto = Regex.Replace(Regex.Replace(File.ReadAllText(archivo), @"/\*.*?\*/", " ", RegexOptions.Singleline, TimeSpan.FromSeconds(2)), @"--[^\n]*", " ", RegexOptions.None, TimeSpan.FromSeconds(2));
            foreach (var sentencia in texto.Split(';'))
            {
                var origen = TablaDeLaSentencia().Match(sentencia);
                if (!origen.Success)
                {
                    continue;
                }

                var tabla = origen.Groups["tabla"].Value.ToLowerInvariant();
                foreach (var destino in Referencia().Matches(sentencia).Select(m => m.Groups["destino"].Value.ToLowerInvariant()).Distinct())
                {
                    var moduloOrigen = ModuloDeTabla(tabla);
                    var moduloDestino = ModuloDeTabla(destino);
                    if (moduloDestino is null || moduloOrigen == moduloDestino)
                    {
                        continue;
                    }

                    var admitida = ForaneasPermitidas.Any(f => f.Destino == destino && (f.Origen == "*" || tabla.StartsWith(f.Origen, StringComparison.Ordinal)));
                    var detalle = $"{tabla} -> {destino}";
                    if (!admitida && !permitidas.Any(e => e.Archivo == relativo && e.Detalle == detalle))
                    {
                        violaciones.Add($"{relativo}: llave foránea {detalle}; modelo-logico.md §8 no la admite.");
                    }
                }
            }
        }

        return new ResultadoRegla("(j) las llaves foráneas entre módulos son las de modelo-logico §8", violaciones);
    }
}
