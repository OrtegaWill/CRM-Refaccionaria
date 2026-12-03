using System.Text.RegularExpressions;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// IT-051, criterio 4: todo tipo de folio que un módulo pide (<c>SiguienteAsync(sucursal, "tipo", …)</c>, una constante <c>TipoDeFolio</c> o las constantes de una clase
/// <c>FoliosDe…</c>) existe en el catálogo de CORE (<see cref="SeriesDeFolio.Catalogo"/>). Un tipo que CORE no crea hace que toda operación de ese módulo responda
/// <c>core.serie.no_disponible</c> en una instalación real (el error de <c>ven.venta</c>). Se lee el código fuente: no hay lista escrita a mano.
/// </summary>
public static partial class FoliosDeModulosPruebas
{
    [GeneratedRegex(@"SiguienteAsync\(\s*[^,()]+,\s*""(?<t>[a-z]+\.[a-z_]+)""", RegexOptions.None, 2000)]
    private static partial Regex Directo();

    [GeneratedRegex(@"const\s+string\s+\w*Folio\w*\s*=\s*""(?<t>[a-z]+\.[a-z_]+)""", RegexOptions.None, 2000)]
    private static partial Regex Constante();

    [GeneratedRegex(@"class\s+FoliosDe\w+", RegexOptions.None, 2000)]
    private static partial Regex ClaseDeFolios();

    [GeneratedRegex(@"const\s+string\s+\w+\s*=\s*""(?<t>[a-z]+\.[a-z_]+)""", RegexOptions.None, 2000)]
    private static partial Regex ConstanteCualquiera();

    /// <summary>Los tipos de folio que piden los módulos (sin CORE), con el archivo donde aparecen.</summary>
    public static IReadOnlyList<(string Tipo, string Archivo)> Pedidos(string carpetaDeModulos)
    {
        var pedidos = new List<(string, string)>();
        foreach (var archivo in Directory.EnumerateFiles(carpetaDeModulos, "*.cs", SearchOption.AllDirectories))
        {
            var relativo = Path.GetRelativePath(carpetaDeModulos, archivo).Replace('\\', '/');
            if (relativo.StartsWith("Core/", StringComparison.Ordinal) || relativo.Contains("/obj/", StringComparison.Ordinal) || relativo.Contains("/bin/", StringComparison.Ordinal))
            {
                continue;
            }

            var texto = File.ReadAllText(archivo);
            var encontrados = Directo().Matches(texto).Concat(Constante().Matches(texto));
            if (ClaseDeFolios().IsMatch(texto))
            {
                encontrados = encontrados.Concat(ConstanteCualquiera().Matches(texto));
            }

            pedidos.AddRange(encontrados.Select(m => (m.Groups["t"].Value, relativo)));
        }

        return pedidos;
    }

    public static IReadOnlyList<string> Desconocidos(string carpetaDeModulos, IEnumerable<string> catalogo)
    {
        var conocidos = catalogo.ToHashSet(StringComparer.Ordinal);
        return [.. Pedidos(carpetaDeModulos).Where(p => !conocidos.Contains(p.Tipo)).Select(p => $"{p.Archivo}: {p.Tipo}").Distinct()];
    }

    private static string Real => Path.Combine(ReglasArquitectura.RaizDePlataforma(), "src", "backend", "Modulos");

    [Fact]
    public static void AC_IT051_4_todo_tipo_de_folio_que_piden_los_modulos_existe_en_el_catalogo_de_core()
    {
        var pedidos = Pedidos(Real);

        // El lector funciona: ve los de VEN, FIN e INV (si dejara de verlos, la prueba no probaría nada).
        Assert.Contains(pedidos, p => p.Archivo.StartsWith("Ventas/", StringComparison.Ordinal));
        Assert.Contains(pedidos, p => p.Archivo.StartsWith("Finanzas/", StringComparison.Ordinal));
        Assert.Contains(pedidos, p => p.Archivo.StartsWith("Inventarios/", StringComparison.Ordinal));
        Assert.Empty(Desconocidos(Real, SeriesDeFolio.Catalogo.Select(c => c.Tipo)));
    }

    [Theory]
    [InlineData("class A { Task X() => folios.SiguienteAsync(s, \"zzz.nuevo\", ct); }", "zzz.nuevo")]
    [InlineData("class A { public const string TipoDeFolio = \"zzz.otro\"; }", "zzz.otro")]
    [InlineData("class FoliosDeZzz { public const string Compra = \"zzz.compra\"; }", "zzz.compra")]
    public static void AC_IT051_4_un_tipo_que_core_no_conoce_hace_fallar_la_regla(string codigo, string tipo)
    {
        var carpeta = Directory.CreateTempSubdirectory("folios-it051-");
        try
        {
            var modulo = Directory.CreateDirectory(Path.Combine(carpeta.FullName, "Zzz", "Zzz.Aplicacion"));
            File.WriteAllText(Path.Combine(modulo.FullName, "A.cs"), codigo);

            var desconocidos = Desconocidos(carpeta.FullName, SeriesDeFolio.Catalogo.Select(c => c.Tipo));

            Assert.Equal([$"Zzz/Zzz.Aplicacion/A.cs: {tipo}"], desconocidos);
            Assert.Empty(Desconocidos(carpeta.FullName, [tipo]));
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
    }
}
