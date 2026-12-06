using System.Text.RegularExpressions;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// IT-051, criterio 4: todo tipo de folio que un módulo pide (<c>SiguienteAsync(sucursal, "tipo", …)</c>, una constante <c>TipoDeFolio</c> o las constantes de una clase
/// <c>FoliosDe…</c>) existe en el catálogo de CORE (<see cref="SeriesDeFolio.Catalogo"/>). Un tipo que CORE no crea hace que toda operación de ese módulo responda
/// <c>core.serie.no_disponible</c> en una instalación real (un tipo que CORE no crea). Se lee el código fuente: no hay lista escrita a mano.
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

        pedidos.AddRange(Analizar(carpetaDeModulos).Resueltos);
        return pedidos;
    }


    [GeneratedRegex(@"(?:const|static\s+readonly)\s+string\s+(?<n>\w+)\s*=\s*(?<v>[^;]*);", RegexOptions.None, 2000)]
    private static partial Regex DeclaracionDeCadena();

    [GeneratedRegex(@"(?<![\w])SiguienteAsync\(", RegexOptions.None, 2000)]
    private static partial Regex Llamada();

    [GeneratedRegex(@"^[A-Za-z_]\w*(\.[A-Za-z_]\w*)*$", RegexOptions.None, 2000)]
    private static partial Regex RutaDeNombres();

    private static IEnumerable<string> ArchivosDeModulos(string carpeta) =>
        Directory.EnumerateFiles(carpeta, "*.cs", SearchOption.AllDirectories).Where(a =>
        {
            var r = Path.GetRelativePath(carpeta, a).Replace('\\', '/');
            return !r.StartsWith("Core/", StringComparison.Ordinal) && !r.Contains("/obj/", StringComparison.Ordinal) && !r.Contains("/bin/", StringComparison.Ordinal);
        });

    private static string ModuloDe(string carpeta, string archivo) => Path.GetRelativePath(carpeta, archivo).Replace('\\', '/').Split('/')[0];

    private static List<string> Argumentos(string texto, int despuesDelParentesis)
    {
        var args = new List<string>();
        var nivel = 0;
        var inicio = despuesDelParentesis;
        var cadena = false;
        for (var i = despuesDelParentesis; i < texto.Length; i++)
        {
            var c = texto[i];
            if (cadena)
            {
                if (c == '\\') { i++; } else if (c == '"') { cadena = false; }
                continue;
            }

            if (c == '"') { cadena = true; }
            else if (c is '(' or '[' or '{') { nivel++; }
            else if (c is ')' or ']' or '}')
            {
                if (nivel == 0) { args.Add(texto[inicio..i].Trim()); return args; }
                nivel--;
            }
            else if (c == ',' && nivel == 0) { args.Add(texto[inicio..i].Trim()); inicio = i + 1; }
        }

        return args;
    }

    /// <summary>
    /// Toda llamada a <c>SiguienteAsync</c> de los módulos debe resolver su segundo argumento a un literal: directo, o una constante / <c>static readonly</c> de cadena con literal declarada en
    /// el mismo módulo (cualquier nombre y archivo). Lo que no resuelve (interpolación, concatenación, variable, parámetro, llamada, constante de otro módulo) se reporta como «archivo:línea».
    /// Excepción declarada: el envoltorio de una clase <c>FoliosDe…</c> que reenvía su parámetro; sus tipos son las constantes de esa clase y sus llamadores se revisan igual.
    /// </summary>
    public static (IReadOnlyList<(string Tipo, string Archivo)> Resueltos, IReadOnlyList<string> SinResolver) Analizar(string carpetaDeModulos)
    {
        var archivos = ArchivosDeModulos(carpetaDeModulos).Select(a => (Ruta: a, Relativo: Path.GetRelativePath(carpetaDeModulos, a).Replace('\\', '/'), Texto: File.ReadAllText(a))).ToList();

        // Constantes por módulo: nombre -> valores (null = alguna declaración no es un literal).
        var constantes = new Dictionary<(string, string), List<string?>>();
        foreach (var a in archivos)
        {
            foreach (Match m in DeclaracionDeCadena().Matches(a.Texto))
            {
                var v = m.Groups["v"].Value.Trim();
                var llave = (a.Relativo.Split('/')[0], m.Groups["n"].Value);
                if (!constantes.TryGetValue(llave, out var lista)) { constantes[llave] = lista = []; }
                lista.Add(v.Length >= 2 && v[0] == '"' && v[^1] == '"' && !v[1..^1].Contains('"') && !v[1..^1].Contains('\\') ? v[1..^1] : null);
            }
        }

        var resueltos = new List<(string, string)>();
        var sinResolver = new List<string>();
        foreach (var a in archivos)
        {
            foreach (Match llamada in Llamada().Matches(a.Texto))
            {
                var antes = a.Texto[..llamada.Index];
                var linea = antes.Count(c => c == '\n') + 1;
                var inicioDeLinea = antes.LastIndexOf('\n') + 1;
                if (Regex.IsMatch(antes[inicioDeLinea..], @"(Task|ValueTask)<.*>\s+$", RegexOptions.None, TimeSpan.FromSeconds(2)))
                {
                    continue; // es la declaración del envoltorio, no una llamada
                }

                var lugar = $"{a.Relativo}:{linea}";
                var args = Argumentos(a.Texto, llamada.Index + llamada.Length);
                if (args.Count < 2) { sinResolver.Add($"{lugar} (sin segundo argumento)"); continue; }

                var arg = args[1];
                if (arg.Length >= 2 && arg[0] == '"' && arg[^1] == '"' && !arg[1..^1].Contains('"') && !arg[1..^1].Contains('\\'))
                {
                    resueltos.Add((arg[1..^1], a.Relativo));
                    continue;
                }

                if (!RutaDeNombres().IsMatch(arg)) { sinResolver.Add($"{lugar} ({arg})"); continue; }

                var nombre = arg.Split('.')[^1];
                if (constantes.TryGetValue((a.Relativo.Split('/')[0], nombre), out var valores) && valores.All(v => v is not null))
                {
                    resueltos.AddRange(valores.Select(v => (v!, a.Relativo)));
                    continue;
                }

                // Envoltorio declarado: parámetro de la firma que tiene la llamada, dentro de una clase FoliosDe…
                var firma = antes[Math.Max(0, antes.Length - 400)..];
                var esParametro = Regex.IsMatch(firma, $@"string\s+{Regex.Escape(nombre)}\s*[,)]", RegexOptions.None, TimeSpan.FromSeconds(2));
                if (esParametro && arg == nombre && ClaseDeFolios().IsMatch(a.Texto))
                {
                    continue; // sus tipos entran por las constantes de la clase FoliosDe… (ver Pedidos)
                }

                sinResolver.Add($"{lugar} ({arg})");
            }
        }

        return (resueltos, sinResolver);
    }

    public static IReadOnlyList<string> SinResolver(string carpetaDeModulos) => Analizar(carpetaDeModulos).SinResolver;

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

    [Fact]
    public static void AC_IT388_7_la_orden_de_servicio_usa_la_serie_S_que_se_crea_sola_y_ninguna_letra_se_repite()
    {
        // Literales propios (L4): T4 de SPEC-TAL-001; las demás letras ya eran de otros documentos.
        Assert.Equal('S', SeriesDeFolio.LetraDe("tal.orden"));
        Assert.True(SeriesDeFolio.SeCreaSola("tal.orden"));
        Assert.False(SeriesDeFolio.SeCreaSola("ven.documento"));
        Assert.Single(SeriesDeFolio.Catalogo, c => c.Letra == 'S');
        Assert.Equal(SeriesDeFolio.Catalogo.Count, SeriesDeFolio.Catalogo.Select(c => c.Letra).Distinct().Count());
    }

    [Fact]
    public static void AC_IT051_4_toda_llamada_a_siguiente_resuelve_su_tipo_a_un_literal_conocido()
    {
        var (resueltos, sinResolver) = Analizar(Real);

        Assert.True(resueltos.Count >= 8, "el analizador debe ver las llamadas de VEN, FIN, INV y COM");
        Assert.True(sinResolver.Count == 0, "Llamadas a IFolios.SiguienteAsync cuyo tipo no es un literal conocido: " + string.Join("; ", sinResolver));
    }

    [Theory]
    [InlineData("class A { Task X(string t) => folios.SiguienteAsync(s, t, ct); }")]
    [InlineData("class A { Task X() { var t = \"zzz.\" + n; return folios.SiguienteAsync(s, t, ct); } }")]
    [InlineData("class A { Task X() => folios.SiguienteAsync(s, $\"zzz.{n}\", ct); }")]
    [InlineData("class A { Task X() => folios.SiguienteAsync(s, \"zzz.\" + \"a\", ct); }")]
    [InlineData("class A { Task X() => folios.SiguienteAsync(s, Nombre(), ct); }")]
    [InlineData("class A { const string T = $\"zzz.{n}\"; Task X() => folios.SiguienteAsync(s, T, ct); }")]
    [InlineData("class A { Task X() => folios.SiguienteAsync(s, Otro.Tipo, ct); }")]
    [InlineData("class FoliosDeOtro { Task X(string t) => folios.SiguienteAsync(s, t.ToLower(), ct); }")]
    [InlineData("class A { Task X(string t) => folios.SiguienteAsync(\n s,\n t,\n ct); }")]
    public static void AC_IT051_4_un_tipo_que_no_resuelve_a_literal_hace_fallar_la_regla_y_dice_archivo_y_linea(string codigo)
    {
        var carpeta = Directory.CreateTempSubdirectory("folios-it051-");
        try
        {
            var modulo = Directory.CreateDirectory(Path.Combine(carpeta.FullName, "Zzz", "Zzz.Aplicacion"));
            File.WriteAllText(Path.Combine(modulo.FullName, "A.cs"), codigo);

            var fallas = SinResolver(carpeta.FullName);

            Assert.Single(fallas);
            Assert.StartsWith("Zzz/Zzz.Aplicacion/A.cs:1 ", fallas[0], StringComparison.Ordinal);
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
    }

    [Fact]
    public static void AC_IT051_4_una_constante_de_otro_archivo_del_mismo_modulo_resuelve_y_la_de_otro_modulo_no()
    {
        var carpeta = Directory.CreateTempSubdirectory("folios-it051-");
        try
        {
            var a = Directory.CreateDirectory(Path.Combine(carpeta.FullName, "Zzz", "Zzz.Aplicacion"));
            var b = Directory.CreateDirectory(Path.Combine(carpeta.FullName, "Yyy", "Yyy.Aplicacion"));
            File.WriteAllText(Path.Combine(a.FullName, "Uso.cs"), "class Uso { Task X() => folios.SiguienteAsync(s, Tipos.Uno, ct); Task Y() => folios.SiguienteAsync(s, Fijo, ct); }");
            File.WriteAllText(Path.Combine(a.FullName, "Tipos.cs"), "class Tipos { public const string Uno = \"zzz.uno\"; public static readonly string Fijo = \"zzz.fijo\"; }");
            File.WriteAllText(Path.Combine(b.FullName, "Ajeno.cs"), "class Ajeno { Task X() => folios.SiguienteAsync(s, Tipos.Uno, ct); }");

            var (resueltos, sinResolver) = Analizar(carpeta.FullName);

            Assert.Equal(["zzz.fijo", "zzz.uno"], resueltos.Select(r => r.Tipo).Order().ToArray());
            Assert.Single(sinResolver);
            Assert.StartsWith("Yyy/Yyy.Aplicacion/Ajeno.cs:1 ", sinResolver[0], StringComparison.Ordinal);
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
    }

    [Fact]
    public static void AC_IT051_4_el_envoltorio_declarado_de_una_clase_foliosde_reenvia_su_parametro_y_sus_tipos_se_validan()
    {
        var carpeta = Directory.CreateTempSubdirectory("folios-it051-");
        try
        {
            var a = Directory.CreateDirectory(Path.Combine(carpeta.FullName, "Zzz", "Zzz.Aplicacion"));
            File.WriteAllText(Path.Combine(a.FullName, "F.cs"),
                "class FoliosDeZzz(IFolios folios) { public const string Uno = \"zzz.uno\"; public Task<Resultado<FolioAsignado>> SiguienteAsync(Guid s, string tipoDocumento, CancellationToken c) =>\n folios.SiguienteAsync(s, tipoDocumento, c); }");

            Assert.Empty(SinResolver(carpeta.FullName));
            Assert.Equal(["Zzz/Zzz.Aplicacion/F.cs: zzz.uno"], Desconocidos(carpeta.FullName, ["otro.tipo"]));
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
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
