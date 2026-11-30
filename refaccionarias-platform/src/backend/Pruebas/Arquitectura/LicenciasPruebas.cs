using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>DEC-062: sin paquetes GPL, directos ni transitivos; IT-007: sin licencia no verificada (pendiente 13 de IT-001).</summary>
public sealed class LicenciasPruebas
{
    [Theory]
    [InlineData("GPL-2.0-only WITH Universal-FOSS-exception-1.0", true)]
    [InlineData("GPL-3.0-or-later", true)]
    [InlineData("LGPL-2.1-only", true)]
    [InlineData("AGPL-3.0-only", true)]
    [InlineData("url:https://www.gnu.org/licenses/old-licenses/gpl-2.0.html", true)]
    [InlineData("MIT", false)]
    [InlineData("Apache-2.0", false)]
    [InlineData("MIT OR Apache-2.0", false)]
    public void Reconoce_las_licencias_de_la_familia_GPL(string licencia, bool esperado)
    {
        Assert.Equal(esperado, LicenciasDePaquetes.EsCopyleftFuerte(licencia));
    }

    private static string Backend() => Path.Combine(ReglasArquitectura.RaizDePlataforma(), "src", "backend");

    private static string ArchivoRevisadas() => Path.Combine(Backend(), "Pruebas", "Arquitectura", "Reglas", "licencias-revisadas.json");

    private static LicenciasDePaquetes.Revisada Rev(string paquete, string version, string licencia = "MIT") =>
        new(paquete, version, licencia, "https://ejemplo.test/licencia");

    [Fact]
    public void Todo_paquete_de_la_solucion_tiene_licencia_permisiva_o_revision_manual()
    {
        var paquetes = LicenciasDePaquetes.Listar(Backend());

        Assert.True(paquetes.Count > 20, "No se leyeron los paquetes: ¿falta restaurar?");
        Assert.DoesNotContain(paquetes, p => p.Licencia == "nuspec-no-encontrado");
        var problemas = LicenciasDePaquetes.Evaluar(paquetes, LicenciasDePaquetes.CargarRevisadas(ArchivoRevisadas()));
        Assert.True(problemas.Count == 0, "Problemas de licencia (DEC-062, IT-007): " + string.Join("; ", problemas));
    }

    [Fact]
    public void Ningun_paquete_de_la_solucion_tiene_licencia_GPL()
    {
        var gpl = LicenciasDePaquetes.Listar(Backend()).Where(p => LicenciasDePaquetes.EsCopyleftFuerte(p.Licencia)).Select(p => $"{p.Nombre} {p.Version} ({p.Licencia})");
        Assert.True(!gpl.Any(), "Paquetes con licencia GPL: " + string.Join(", ", gpl));
    }

    [Fact]
    public void La_lista_de_licencias_revisadas_esta_completa_y_es_valida()
    {
        var revisadas = LicenciasDePaquetes.CargarRevisadas(ArchivoRevisadas());
        Assert.NotEmpty(revisadas);
        var problemas = LicenciasDePaquetes.ProblemasDeLaLista(revisadas);
        Assert.True(problemas.Count == 0, string.Join("; ", problemas));
    }

    [Fact]
    public void Una_licencia_declarada_solo_en_archivo_se_lee_como_tal()
    {
        // El nuspec real de un paquete con <license type="file"> no está en la solución: se prueba la lectura con un nuspec de muestra.
        var raiz = Path.Combine(Path.GetTempPath(), "licencias-" + Guid.NewGuid().ToString("N"));
        try
        {
            var proyecto = Path.Combine(raiz, "backend", "P", "obj");
            var paquetes = Path.Combine(raiz, "paquetes");
            Directory.CreateDirectory(proyecto);
            foreach (var (nombre, licencia) in new[]
            {
                ("archivo", "<license type=\"file\">LICENSE.txt</license>"),
                ("vacio", ""),
                ("expresion", "<license type=\"expression\">MIT</license>"),
            })
            {
                var carpeta = Path.Combine(paquetes, nombre, "1.0.0");
                Directory.CreateDirectory(carpeta);
                File.WriteAllText(Path.Combine(carpeta, nombre + ".nuspec"), $"<package><metadata><id>{nombre}</id>{licencia}</metadata></package>");
            }

            var assets = System.Text.Json.JsonSerializer.Serialize(new
            {
                packageFolders = new Dictionary<string, object> { [paquetes] = new { } },
                libraries = new Dictionary<string, object>
                {
                    ["archivo/1.0.0"] = new { type = "package" },
                    ["vacio/1.0.0"] = new { type = "package" },
                    ["expresion/1.0.0"] = new { type = "package" },
                },
            });
            File.WriteAllText(Path.Combine(proyecto, "project.assets.json"), assets);

            var leidos = LicenciasDePaquetes.Listar(Path.Combine(raiz, "backend")).ToDictionary(p => p.Nombre, p => p.Licencia);
            Assert.Equal("archivo:LICENSE.txt", leidos["archivo"]);
            Assert.Equal("sin-licencia-declarada", leidos["vacio"]);
            Assert.Equal("MIT", leidos["expresion"]);
        }
        finally
        {
            Directory.Delete(raiz, recursive: true);
        }
    }

    [Theory]
    [InlineData("archivo:LICENSE.txt")]
    [InlineData("url:http://opensource.org/licenses/mit-license.php")]
    [InlineData("sin-licencia-declarada")]
    [InlineData("nuspec-no-encontrado")]
    public void Un_paquete_sin_licencia_verificable_y_sin_revision_falla(string licencia)
    {
        var problemas = LicenciasDePaquetes.Evaluar([new("Paquete.X", "1.0.0", licencia)], []);
        Assert.Single(problemas);
    }

    [Theory]
    [InlineData("archivo:LICENSE.txt")]
    [InlineData("url:http://opensource.org/licenses/mit-license.php")]
    [InlineData("sin-licencia-declarada")]
    public void Un_paquete_sin_licencia_verificable_pasa_con_revision_de_su_version_exacta(string licencia)
    {
        var problemas = LicenciasDePaquetes.Evaluar([new("Paquete.X", "1.0.0", licencia)], [Rev("paquete.x", "1.0.0")]);
        Assert.Empty(problemas);
    }

    [Fact]
    public void Una_revision_de_otra_version_no_vale()
    {
        var problemas = LicenciasDePaquetes.Evaluar([new("Paquete.X", "1.0.1", "archivo:LICENSE.txt")], [Rev("Paquete.X", "1.0.0")]);
        Assert.Single(problemas);
    }

    [Fact]
    public void Una_revision_de_otro_paquete_no_vale()
    {
        var problemas = LicenciasDePaquetes.Evaluar([new("Paquete.X", "1.0.0", "archivo:LICENSE.txt")], [Rev("Paquete.Y", "1.0.0")]);
        Assert.Single(problemas);
    }

    [Theory]
    [InlineData("GPL-3.0-only")]
    [InlineData("LGPL-2.1-only")]
    [InlineData("AGPL-3.0-or-later")]
    [InlineData("url:https://www.gnu.org/licenses/gpl-3.0.html")]
    public void Una_licencia_GPL_falla_siempre_aun_con_revision(string licencia)
    {
        Assert.Single(LicenciasDePaquetes.Evaluar([new("Paquete.X", "1.0.0", licencia)], []));
        Assert.Single(LicenciasDePaquetes.Evaluar([new("Paquete.X", "1.0.0", licencia)], [Rev("Paquete.X", "1.0.0")]));
        Assert.Single(LicenciasDePaquetes.Evaluar([new("Paquete.X", "1.0.0", licencia)], [Rev("Paquete.X", "1.0.0", licencia)]));
    }

    [Fact]
    public void Una_licencia_SPDX_permisiva_pasa_sin_revision()
    {
        Assert.Empty(LicenciasDePaquetes.Evaluar([new("A", "1", "MIT"), new("B", "2", "MIT OR Apache-2.0")], []));
    }

    [Fact]
    public void La_lista_de_revisadas_rechaza_entradas_malas()
    {
        Assert.Empty(LicenciasDePaquetes.ProblemasDeLaLista([Rev("A", "1")]));
        Assert.NotEmpty(LicenciasDePaquetes.ProblemasDeLaLista([Rev("A", "")]));
        Assert.NotEmpty(LicenciasDePaquetes.ProblemasDeLaLista([Rev("A", "1", "GPL-3.0-only")]));
        Assert.NotEmpty(LicenciasDePaquetes.ProblemasDeLaLista([Rev("A", "1", "url:https://x")]));
        Assert.NotEmpty(LicenciasDePaquetes.ProblemasDeLaLista([new("A", "1", "MIT", "")]));
        Assert.NotEmpty(LicenciasDePaquetes.ProblemasDeLaLista([Rev("A", "1"), Rev("a", "1")]));
    }

    [Fact]
    public void La_lista_incluye_el_proveedor_de_mysql_y_el_conector_con_licencia_MIT()
    {
        var paquetes = LicenciasDePaquetes.Listar(Backend());
        Assert.Equal("MIT", paquetes.Single(p => p.Nombre == "Microting.EntityFrameworkCore.MySql").Licencia);
        Assert.Equal("MIT", paquetes.Single(p => p.Nombre == "MySqlConnector").Licencia);
        Assert.DoesNotContain(paquetes, p => p.Nombre is "MySql.Data" or "MySql.EntityFrameworkCore" or "Pomelo.EntityFrameworkCore.MySql");
    }
}
