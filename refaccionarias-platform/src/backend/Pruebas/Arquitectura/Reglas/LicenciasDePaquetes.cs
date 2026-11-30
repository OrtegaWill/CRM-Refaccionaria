using System.Text.Json;
using System.Text.RegularExpressions;

namespace Plataforma.Pruebas.Arquitectura.Reglas;

/// <summary>
/// DEC-062: ningún paquete de la solución, directo ni transitivo, puede tener licencia GPL (el producto se licencia
/// e instala en clientes). Lee <c>obj/project.assets.json</c> de cada proyecto y el <c>.nuspec</c> de cada paquete.
/// IT-007 (pendiente 13 de IT-001): un paquete cuya licencia está solo en un archivo o en una dirección web, o que
/// no declara ninguna, falla salvo que esté en <c>licencias-revisadas.json</c> con su versión exacta.
/// </summary>
public static partial class LicenciasDePaquetes
{
    public sealed record Paquete(string Nombre, string Version, string Licencia);

    [GeneratedRegex(@"<license[^>]*type=""expression""[^>]*>([^<]*)<", RegexOptions.IgnoreCase)]
    private static partial Regex Expresion();

    [GeneratedRegex(@"<license[^>]*type=""file""[^>]*>([^<]*)<", RegexOptions.IgnoreCase)]
    private static partial Regex Archivo();

    [GeneratedRegex(@"<licenseUrl>([^<]*)<", RegexOptions.IgnoreCase)]
    private static partial Regex Url();

    /// <summary>Cualquier licencia de la familia GPL (GPL, LGPL, AGPL), con o sin excepciones.</summary>
    public static bool EsCopyleftFuerte(string licencia) => licencia.Contains("GPL", StringComparison.OrdinalIgnoreCase);

    /// <summary>Una licencia revisada a mano: solo vale para esa versión exacta del paquete.</summary>
    public sealed record Revisada(string Paquete, string Version, string Licencia, string Fuente);

    public static bool EsExpresionSpdx(string licencia) =>
        !licencia.StartsWith("url:", StringComparison.Ordinal)
        && !licencia.StartsWith("archivo:", StringComparison.Ordinal)
        && licencia is not ("sin-licencia-declarada" or "nuspec-no-encontrado");

    public static IReadOnlyList<Revisada> CargarRevisadas(string ruta)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(ruta));
        return [.. json.RootElement.GetProperty("revisadas").EnumerateArray().Select(e => new Revisada(
            e.GetProperty("paquete").GetString() ?? "",
            e.GetProperty("version").GetString() ?? "",
            e.GetProperty("licencia").GetString() ?? "",
            e.GetProperty("fuente").GetString() ?? ""))];
    }

    /// <summary>Problemas de la lista de excepciones misma: campos vacíos, fuente que no es https, licencia GPL, duplicados.</summary>
    public static IReadOnlyList<string> ProblemasDeLaLista(IReadOnlyList<Revisada> revisadas)
    {
        var problemas = new List<string>();
        foreach (var r in revisadas)
        {
            var nombre = $"{r.Paquete} {r.Version}";
            if (string.IsNullOrWhiteSpace(r.Paquete) || string.IsNullOrWhiteSpace(r.Version) || string.IsNullOrWhiteSpace(r.Licencia))
            {
                problemas.Add($"Excepción incompleta: {nombre}");
            }
            else if (!EsExpresionSpdx(r.Licencia) || EsCopyleftFuerte(r.Licencia))
            {
                problemas.Add($"La licencia revisada de {nombre} no es una licencia permisiva identificada: {r.Licencia}");
            }

            if (!r.Fuente.StartsWith("https://", StringComparison.Ordinal))
            {
                problemas.Add($"La excepción de {nombre} no tiene fuente https");
            }
        }

        problemas.AddRange(revisadas.GroupBy(r => (r.Paquete.ToLowerInvariant(), r.Version)).Where(g => g.Count() > 1)
            .Select(g => $"Excepción duplicada: {g.Key.Item1} {g.Key.Version}"));
        return problemas;
    }

    /// <summary>
    /// Problemas de licencia de los paquetes. GPL falla siempre, aun con excepción. Licencia solo en archivo o en dirección
    /// web, sin licencia o sin nuspec: falla salvo excepción del mismo paquete y la misma versión.
    /// </summary>
    public static IReadOnlyList<string> Evaluar(IEnumerable<Paquete> paquetes, IReadOnlyList<Revisada> revisadas)
    {
        var problemas = new List<string>();
        foreach (var p in paquetes)
        {
            var nombre = $"{p.Nombre} {p.Version} ({p.Licencia})";
            if (EsCopyleftFuerte(p.Licencia))
            {
                problemas.Add("Licencia GPL: " + nombre);
            }
            else if (!EsExpresionSpdx(p.Licencia) && !revisadas.Any(r =>
                string.Equals(r.Paquete, p.Nombre, StringComparison.OrdinalIgnoreCase) && r.Version == p.Version
                && !string.IsNullOrWhiteSpace(r.Licencia) && !EsCopyleftFuerte(r.Licencia)))
            {
                problemas.Add("Licencia no verificable y sin revisión manual para esta versión: " + nombre);
            }
        }

        return problemas;
    }

    public static IReadOnlyList<Paquete> Listar(string carpetaBackend)
    {
        var paquetes = new Dictionary<string, Paquete>();
        foreach (var archivo in Directory.EnumerateFiles(carpetaBackend, "project.assets.json", SearchOption.AllDirectories))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(archivo));
            var raices = json.RootElement.GetProperty("packageFolders").EnumerateObject().Select(p => p.Name).ToList();
            foreach (var libreria in json.RootElement.GetProperty("libraries").EnumerateObject())
            {
                if (libreria.Value.GetProperty("type").GetString() != "package")
                {
                    continue;
                }

                var partes = libreria.Name.Split('/');
                var clave = libreria.Name.ToLowerInvariant();
                if (!paquetes.ContainsKey(clave))
                {
                    paquetes[clave] = new Paquete(partes[0], partes[1], LeerLicencia(raices, partes[0], partes[1]));
                }
            }
        }

        return [.. paquetes.Values.OrderBy(p => p.Nombre, StringComparer.OrdinalIgnoreCase)];
    }

    private static string LeerLicencia(List<string> raices, string nombre, string version)
    {
        foreach (var raiz in raices)
        {
            var nuspec = Path.Combine(raiz, nombre.ToLowerInvariant(), version, nombre.ToLowerInvariant() + ".nuspec");
            if (!File.Exists(nuspec))
            {
                continue;
            }

            var texto = File.ReadAllText(nuspec);
            if (Expresion().Match(texto) is { Success: true } expresion)
            {
                return expresion.Groups[1].Value.Trim();
            }

            if (Archivo().Match(texto) is { Success: true } archivo)
            {
                return "archivo:" + archivo.Groups[1].Value.Trim();
            }

            return Url().Match(texto) is { Success: true } url ? "url:" + url.Groups[1].Value.Trim() : "sin-licencia-declarada";
        }

        return "nuspec-no-encontrado";
    }
}
