using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Plataforma.Herramientas.CatalogosSat;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>SPEC-FIS-001 §6.1 punto 15 (IT-064, DEC-176): la herramienta que convierte el <c>.xls</c> del SAT en el ZIP de carga. Con un libro inventado y literales propios (L4).</summary>
public sealed class ConversorDeCatalogosPruebas
{
    private static Dictionary<string, string> Convertir(XlsSintetico libro)
    {
        using var zip = new MemoryStream();
        _ = ConversorDeCatalogos.Convertir(new MemoryStream(libro.Escribir()), "libro-inventado.xls", new DateOnly(2026, 11, 20), zip);
        zip.Position = 0;
        using var leido = new ZipArchive(zip, ZipArchiveMode.Read);
        return leido.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var lector = new StreamReader(e.Open(), Encoding.UTF8);
            return lector.ReadToEnd();
        });
    }

    private static string[] Renglones(Dictionary<string, string> zip, string catalogo) => zip[catalogo + ".csv"].Split('\n', StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public void Punto_15_escribe_los_17_catalogos_con_su_manifiesto_y_las_huellas()
    {
        var libro = XlsSintetico.Completo();
        var zip = Convertir(libro);

        Assert.Equal(18, zip.Count);
        using var manifiesto = JsonDocument.Parse(zip["manifiesto.json"]);
        var raiz = manifiesto.RootElement;
        Assert.Equal("libro-inventado.xls", raiz.GetProperty("archivoOriginal").GetString());
        Assert.Equal("2026-11-20", raiz.GetProperty("publicadoEn").GetString());
        Assert.Equal(Convert.ToHexString(SHA256.HashData(libro.Escribir())), raiz.GetProperty("sha256").GetString());
        var catalogos = raiz.GetProperty("catalogos").EnumerateArray().ToList();
        Assert.Equal(17, catalogos.Count);
        foreach (var c in catalogos)
        {
            var contenido = zip[c.GetProperty("archivo").GetString()!];
            Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(contenido))), c.GetProperty("sha256").GetString());
            Assert.Equal(contenido.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length - 1, c.GetProperty("filas").GetInt32());
        }
    }

    [Fact]
    public void Punto_15_las_claves_conservan_sus_ceros_y_las_columnas_de_persona_y_regimen_se_normalizan()
    {
        var zip = Convertir(XlsSintetico.Completo());

        Assert.Equal("\"07\",\"Forma inventada\",\"2022-01-01\",\"\"", Renglones(zip, "c_FormaPago")[1]);
        Assert.Equal("\"009\",\"Impuesto inventado\",\"2022-01-01\",\"\"", Renglones(zip, "c_Impuesto")[1]);
        Assert.Equal("\"04\",\"Relación inventada\",\"2022-01-01\",\"\"", Renglones(zip, "c_TipoRelacion")[1]);
        Assert.Equal(["\"clave\",\"descripcion\",\"vigente_desde\",\"vigente_hasta\",\"fisica\",\"moral\"",
            "\"901\",\"Régimen inventado moral\",\"2022-01-01\",\"\",\"0\",\"1\"",
            "\"902\",\"Régimen inventado, \"\"físico\"\"\",\"2022-01-01\",\"2026-11-29\",\"1\",\"0\""], Renglones(zip, "c_RegimenFiscal"));
        Assert.Equal(["\"clave\",\"descripcion\",\"vigente_desde\",\"vigente_hasta\",\"fisica\",\"moral\",\"regimenes\"",
            "\"U01\",\"Uso inventado\",\"2022-01-01\",\"\",\"1\",\"0\",\"901,902\"",
            "\"U02\",\"Uso de un solo régimen\",\"2022-01-01\",\"\",\"1\",\"1\",\"901\""], Renglones(zip, "c_UsoCFDI"));
        Assert.Equal(["\"00000007\",\"Producto inventado\",\"2022-01-01\",\"\"", "\"99999998\",\"Otro producto inventado\",\"2022-01-01\",\"\""], Renglones(zip, "c_ClaveProdServ")[1..]);
        Assert.Equal("\"Q9\",\"Unidad inventada\",\"2022-01-01\",\"\"", Renglones(zip, "c_ClaveUnidad")[1]);
        Assert.Equal("\"Inventado\",\"Inventado\",\"2022-01-01\",\"\"", Renglones(zip, "c_TipoFactor")[1]);
    }

    [Fact]
    public void Punto_15_une_las_partes_del_codigo_postal_y_numera_las_tasas_sin_redondearlas()
    {
        var zip = Convertir(XlsSintetico.Completo());

        Assert.Equal(["\"00007\",\"00007\",\"2022-01-01\",\"\"", "\"99998\",\"99998\",\"2022-01-01\",\"\""], Renglones(zip, "c_CodigoPostal")[1..]);
        Assert.Equal(["\"001\",\"XXX Tasa Fijo 0.123456\",\"2022-01-01\",\"\",\"Fijo\",\"\",\"0.123456\",\"XXX\",\"Tasa\",\"1\",\"0\"",
            "\"002\",\"YYY Cuota Rango 0 7.5\",\"2022-01-01\",\"\",\"Rango\",\"0\",\"7.5\",\"YYY\",\"Cuota\",\"0\",\"1\""], Renglones(zip, "c_TasaOCuota")[1..]);
        Assert.Single(Renglones(zip, "c_TipoDeComprobante")[1..]);
    }

    public static TheoryData<string, string> Defectos => new()
    {
        { "sin-hoja", "c_Meses" },
        { "sin-columna", "Moral" },
        { "clave-sin-ceros", "longitud" },
        { "clave-repetida", "repetida" },
        { "persona-ilegible", "Sí o No" },
        { "fecha-como-texto", "fecha" },
        { "no-es-xls", "no se puede leer" },
        { "sin-columna-de-fin", "c_Meses no tiene la fecha de fin" },
        { "fin-renombrada-en-hoja-partida", "c_CodigoPostal_Parte_2 no tiene la fecha de fin" },
    };

    [Theory]
    [MemberData(nameof(Defectos))]
    public void Punto_15_un_diseno_distinto_detiene_la_conversion_y_no_deja_salida(string defecto, string seDice)
    {
        var libro = XlsSintetico.Completo();
        switch (defecto)
        {
            case "sin-hoja":
                _ = libro.Quitar("c_Meses");
                break;
            case "sin-columna":
                libro.Hoja("c_RegimenFiscal")[4][3] = "Otra";
                break;
            case "clave-sin-ceros":
                libro.Hoja("c_CodigoPostal_Parte_2").Add([7.0, "XXX", new DateTime(2022, 1, 1)]);
                break;
            case "clave-repetida":
                libro.Hoja("c_CodigoPostal_Parte_2").Add(["00007", "XXX", new DateTime(2022, 1, 1)]);
                break;
            case "persona-ilegible":
                libro.Hoja("c_UsoCFDI")[6][2] = "Tal vez";
                break;
            case "fecha-como-texto":
                libro.Hoja("c_FormaPago")[5][2] = "01/01/2022";
                break;
            case "sin-columna-de-fin":
                libro.Hoja("c_Meses")[4][3] = null;
                break;
            case "fin-renombrada-en-hoja-partida":
                libro.Hoja("c_CodigoPostal_Parte_2")[4] = ["c_CodigoPostal", "c_Estado", "Fecha inicio de vigencia", "Hasta"];
                break;
        }

        var carpeta = Directory.CreateTempSubdirectory("catalogos-sat").FullName;
        try
        {
            var origen = Path.Combine(carpeta, "libro_20261120.xls");
            File.WriteAllBytes(origen, defecto == "no-es-xls" ? "esto no es un libro"u8.ToArray() : libro.Escribir());
            var destino = Path.Combine(carpeta, "salida.zip");
            using var errores = new StringWriter();

            var codigo = Conversion.Ejecutar([origen, destino], TextWriter.Null, errores);

            Assert.Equal(1, codigo);
            Assert.Contains(seDice, errores.ToString(), StringComparison.Ordinal);
            Assert.False(File.Exists(destino));
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    [Fact]
    public void Punto_15_la_linea_de_comandos_toma_la_fecha_del_nombre_del_archivo_y_la_exige_si_no_la_trae()
    {
        var carpeta = Directory.CreateTempSubdirectory("catalogos-sat").FullName;
        try
        {
            var conFecha = Path.Combine(carpeta, "catalogo_V_4_20261231.xls");
            var sinFecha = Path.Combine(carpeta, "catalogo.xls");
            File.WriteAllBytes(conFecha, XlsSintetico.Completo().Escribir());
            File.Copy(conFecha, sinFecha);
            var destino = Path.Combine(carpeta, "salida.zip");

            Assert.Equal(2, Conversion.Ejecutar([sinFecha, destino], TextWriter.Null, TextWriter.Null));
            Assert.False(File.Exists(destino));
            Assert.Equal(0, Conversion.Ejecutar([conFecha, destino], TextWriter.Null, TextWriter.Null));
            using (var zip = ZipFile.OpenRead(destino))
            using (var manifiesto = JsonDocument.Parse(zip.GetEntry("manifiesto.json")!.Open()))
            {
                Assert.Equal("2026-12-31", manifiesto.RootElement.GetProperty("publicadoEn").GetString());
            }

            Assert.Equal(0, Conversion.Ejecutar([sinFecha, destino, "--publicado", "2026-10-02"], TextWriter.Null, TextWriter.Null));
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }
}
