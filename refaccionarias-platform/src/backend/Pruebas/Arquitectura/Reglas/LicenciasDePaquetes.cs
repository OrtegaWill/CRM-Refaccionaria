using System.Text.Json;
using System.Text.RegularExpressions;

namespace Plataforma.Pruebas.Arquitectura.Reglas;

/// <summary>
/// DEC-062: ningún paquete de la solución, directo ni transitivo, puede tener licencia GPL (el producto se licencia
/// e instala en clientes). Lee <c>obj/project.assets.json</c> de cada proyecto y el <c>.nuspec</c> de cada paquete.
/// </summary>
public static partial class LicenciasDePaquetes
{
    public sealed record Paquete(string Nombre, string Version, string Licencia);

    [GeneratedRegex(@"<license[^>]*type=""expression""[^>]*>([^<]*)<", RegexOptions.IgnoreCase)]
    private static partial Regex Expresion();

    [GeneratedRegex(@"<licenseUrl>([^<]*)<", RegexOptions.IgnoreCase)]
    private static partial Regex Url();

    /// <summary>Cualquier licencia de la familia GPL (GPL, LGPL, AGPL), con o sin excepciones.</summary>
    public static bool EsCopyleftFuerte(string licencia) => licencia.Contains("GPL", StringComparison.OrdinalIgnoreCase);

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

            return Url().Match(texto) is { Success: true } url ? "url:" + url.Groups[1].Value.Trim() : "sin-licencia-declarada";
        }

        return "nuspec-no-encontrado";
    }
}
