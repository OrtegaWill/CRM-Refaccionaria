using System.Text.RegularExpressions;
using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>ADR-014 D6: la versión de MySQL se escribe en un solo lugar. Criterio 8 de IT-003.</summary>
public sealed partial class VersionMySqlPruebas : IDisposable
{
    private const string Constante = "VersionMySql.cs";

    private readonly string _carpeta = Directory.CreateTempSubdirectory("version-mysql-").FullName;

    public void Dispose() => Directory.Delete(_carpeta, recursive: true);

    // Versión escrita con números: new Version(8, 4...), new MySqlServerVersion("8.4"), ServerVersion.Parse(...), AutoDetect.
    [GeneratedRegex(@"new\s+(System\.)?Version\s*\(\s*\d|MySqlServerVersion\s*\(\s*""|ServerVersion\.(Parse|AutoDetect)|MariaDbServerVersion", RegexOptions.CultureInvariant)]
    private static partial Regex VersionEscrita();

    [GeneratedRegex(@"new\s+MySqlServerVersion\s*\(\s*VersionMySql\.Servidor\s*\)", RegexOptions.CultureInvariant)]
    private static partial Regex ConstruyeConLaConstante();

    [GeneratedRegex(@"new\s+MySqlServerVersion\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex ConstruyeVersion();

    internal static IReadOnlyList<string> Violaciones(string carpeta)
    {
        var resultado = new List<string>();
        foreach (var archivo in Directory.EnumerateFiles(carpeta, "*.cs", SearchOption.AllDirectories))
        {
            var partes = archivo.Split(Path.DirectorySeparatorChar);
            if (partes.Contains("obj") || partes.Contains("bin") || Path.GetFileName(archivo) is Constante or "VersionMySqlPruebas.cs")
            {
                continue;
            }

            var texto = File.ReadAllText(archivo);
            if (VersionEscrita().IsMatch(texto))
            {
                resultado.Add($"{Path.GetRelativePath(carpeta, archivo)} escribe la versión del servidor con números");
            }

            if (ConstruyeVersion().Count(texto) != ConstruyeConLaConstante().Count(texto))
            {
                resultado.Add($"{Path.GetRelativePath(carpeta, archivo)} construye MySqlServerVersion sin VersionMySql.Servidor");
            }
        }

        return resultado;
    }

    [Fact]
    public void AC_IT003_8_ningun_archivo_fuera_de_la_constante_escribe_la_version_de_mysql()
    {
        var backend = Path.Combine(ReglasArquitectura.RaizDePlataforma(), "src", "backend");
        Assert.True(File.Exists(Path.Combine(backend, "Compartido", "Configuracion", Constante)), "Falta la constante única.");
        var violaciones = Violaciones(backend);
        Assert.True(violaciones.Count == 0, string.Join("; ", violaciones));
    }

    [Theory]
    [InlineData("opciones.UseMySql(c, new MySqlServerVersion(new Version(8, 4, 0)));")]
    [InlineData("opciones.UseMySql(c, new MySqlServerVersion(\"8.4.0\"));")]
    [InlineData("opciones.UseMySql(c, ServerVersion.Parse(\"8.4.0\"));")]
    [InlineData("var v = new Version(8, 4);")]
    public void AC_IT003_8_escribir_la_version_en_otro_archivo_hace_fallar_la_prueba(string codigo)
    {
        File.WriteAllText(Path.Combine(_carpeta, "Otro.cs"), codigo);
        Assert.NotEmpty(Violaciones(_carpeta));
    }

    [Fact]
    public void AC_IT003_8_usar_la_constante_no_es_violacion()
    {
        File.WriteAllText(Path.Combine(_carpeta, "Bueno.cs"), "opciones.UseMySql(c, new MySqlServerVersion(VersionMySql.Servidor));");
        Assert.Empty(Violaciones(_carpeta));
    }
}
