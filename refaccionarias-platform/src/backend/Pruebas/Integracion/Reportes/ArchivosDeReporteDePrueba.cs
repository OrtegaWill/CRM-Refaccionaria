using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;
using TimeZoneConverter;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>Una celda leída del archivo: su tipo (<c>n</c>, <c>inlineStr</c> u otro), su valor tal como viene y si su estilo lleva <c>quotePrefix</c>.</summary>
internal sealed record CeldaLeida(string Referencia, string? Tipo, string? Valor, bool Prefijo, bool EsFormula)
{
    public decimal Numero => decimal.Parse(Valor!, NumberStyles.Float, CultureInfo.InvariantCulture);
}

internal sealed record HojaLeida(string Nombre, IReadOnlyDictionary<uint, IReadOnlyList<CeldaLeida>> Filas)
{
    public IReadOnlyList<CeldaLeida> Fila(uint n) => Filas.TryGetValue(n, out var f) ? f : [];

    public uint Ultima => Filas.Keys.Max();

    public string Texto(uint fila, int columna) => Fila(fila).ElementAtOrDefault(columna)?.Valor ?? string.Empty;
}

/// <summary>
/// Lectores de los archivos exportados que abren el archivo de verdad (I14, SPEC-REP-001 §6.1 punto 4): la hoja con <c>SpreadsheetDocument.Open</c> y el PDF por el texto de sus páginas.
/// Los formatos esperados están escritos aquí con sus propios literales (L4), no con los del escritor.
/// </summary>
internal static class ArchivosDeReporte
{
    public const uint PrimeraFilaDeDatos = 8;

    public static IReadOnlyList<HojaLeida> Hojas(byte[] xlsx)
    {
        using var documento = SpreadsheetDocument.Open(new MemoryStream(xlsx), false);
        var libro = documento.WorkbookPart!;
        var formatos = libro.WorkbookStylesPart!.Stylesheet!.CellFormats!.Elements<CellFormat>().ToList();
        var hojas = new List<HojaLeida>();
        foreach (var hoja in libro.Workbook.Sheets!.Elements<Sheet>())
        {
            var parte = (WorksheetPart)libro.GetPartById(hoja.Id!);
            var filas = new Dictionary<uint, IReadOnlyList<CeldaLeida>>();
            foreach (var fila in parte.Worksheet.Descendants<Row>())
            {
                filas[fila.RowIndex!.Value] =
                [
                    .. fila.Elements<Cell>().Select(c => new CeldaLeida(
                        c.CellReference!.Value!,
                        c.DataType is null ? null : (c.DataType.Value == CellValues.InlineString ? "inlineStr" : c.DataType.Value == CellValues.Number ? "n" : c.DataType.InnerText),
                        c.InlineString is not null ? c.InlineString.Text?.Text : c.CellValue?.Text,
                        c.StyleIndex is { } s && formatos[(int)s.Value].QuotePrefix?.Value == true,
                        c.CellFormula is not null)),
                ];
            }

            hojas.Add(new HojaLeida(hoja.Name!.Value!, filas));
        }

        return hojas;
    }

    /// <summary>El validador del formato de OpenXml: un archivo bien formado no trae errores.</summary>
    public static IReadOnlyList<string> ErroresDeFormato(byte[] xlsx)
    {
        using var documento = SpreadsheetDocument.Open(new MemoryStream(xlsx), false);
        return [.. new OpenXmlValidator().Validate(documento).Select(e => $"{e.Description} ({e.Path?.XPath})")];
    }

    /// <summary>Sin fórmulas, vínculos externos ni macros: ni elementos, ni partes, ni entradas del paquete.</summary>
    public static void AssertSinFormulasNiVinculosNiMacros(byte[] xlsx)
    {
        using (var documento = SpreadsheetDocument.Open(new MemoryStream(xlsx), false))
        {
            foreach (var parte in documento.WorkbookPart!.WorksheetParts)
            {
                Assert.Empty(parte.Worksheet.Descendants<CellFormula>());
                Assert.DoesNotContain(parte.Worksheet.Descendants<Cell>(), c => c.DataType?.Value == CellValues.String);   // «str» es el resultado de una fórmula
            }

            Assert.Empty(documento.WorkbookPart.ExternalWorkbookParts);
            Assert.Null(documento.WorkbookPart.VbaProjectPart);
        }

        using var zip = new ZipArchive(new MemoryStream(xlsx), ZipArchiveMode.Read);
        foreach (var entrada in zip.Entries)
        {
            Assert.DoesNotContain("vba", entrada.FullName, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("externalLink", entrada.FullName, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>El texto de todas las partes del paquete (incluidas las ocultas y las propiedades), para buscar lo que no debe estar.</summary>
    public static string TodoElTexto(byte[] xlsx)
    {
        using var zip = new ZipArchive(new MemoryStream(xlsx), ZipArchiveMode.Read);
        var texto = new StringBuilder();
        foreach (var entrada in zip.Entries)
        {
            using var lector = new StreamReader(entrada.Open(), Encoding.UTF8);
            _ = texto.Append(entrada.FullName).Append('\n').Append(lector.ReadToEnd()).Append('\n');
        }

        return texto.ToString();
    }

    /// <summary>
    /// El texto de las páginas del PDF: cada cadena de <c>Tj</c> de los flujos de contenido de las páginas, en su orden y una por línea. La tipografía va con codificación WinAnsi, así que las cadenas
    /// son texto legible.
    /// </summary>
    public static string TextoDelPdf(byte[] pdf)
    {
        var crudo = Encoding.Latin1.GetString(pdf);
        Assert.StartsWith("%PDF-", crudo, StringComparison.Ordinal);
        var texto = new StringBuilder();
        foreach (Match pagina in Regex.Matches(crudo, @"/Type/Page/.*?/Contents (\d+) 0 R", RegexOptions.Singleline))
        {
            var objeto = Regex.Match(crudo, $@"(?<![0-9]){pagina.Groups[1].Value} 0 obj(?<dic>.*?)stream\r?\n", RegexOptions.Singleline);
            Assert.True(objeto.Success, "El flujo de contenido de una página no está.");
            var inicio = objeto.Index + objeto.Length;
            var fin = crudo.IndexOf("endstream", inicio, StringComparison.Ordinal);
            using var comprimido = new MemoryStream(pdf, inicio, fin - inicio);
            using var descomprimido = new ZLibStream(comprimido, CompressionMode.Decompress);
            using var lector = new StreamReader(descomprimido, Encoding.Latin1);
            var contenido = lector.ReadToEnd();
            foreach (Match m in Regex.Matches(contenido, @"\(((?:\\.|[^\\)])*)\)\s*Tj", RegexOptions.Singleline))
            {
                _ = texto.Append(Desescapar(m.Groups[1].Value)).Append('\n');
            }
        }

        return texto.ToString();
    }

    /// <summary>¿Aparece el texto en el PDF? Las palabras van separadas y el guion parte líneas: se compara sin espacios.</summary>
    public static bool PdfContiene(string textoDelPdf, string esperado) =>
        Sin(textoDelPdf).Contains(Sin(esperado), StringComparison.Ordinal);

    private static string Sin(string t) => Regex.Replace(t, @"\s+", string.Empty);

    private static string Desescapar(string s) =>
        Regex.Replace(s, @"\\(?:([0-7]{1,3})|(.))", m => m.Groups[1].Success ? ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString() : m.Groups[2].Value switch { "n" => "\n", "r" => "\r", "t" => "\t", var o => o }, RegexOptions.Singleline);

    // ---- I14: el archivo contra el JSON de la pantalla ----

    /// <summary>
    /// Una columna del JSON con su título y su tipo, y lo que dice cada total declarado fuera de las columnas. Un reporte «al momento» no trae zona en el JSON: <c>zonaSinPeriodo</c> es la de la empresa del
    /// escenario (la del escenario base es UTC).
    /// </summary>
    public static void AssertHojaIgualAlJson(byte[] xlsx, JsonElement json, IReadOnlyDictionary<string, (string Titulo, string Tipo)> totalesDeclarados, string reporte, string zonaSinPeriodo = "UTC")
    {
        var hoja = Hojas(xlsx)[0];
        Assert.Equal("Reporte", hoja.Nombre);
        var columnas = json.GetProperty("columnas").EnumerateArray().Select(c => (Clave: c.GetProperty("clave").GetString()!, Titulo: c.GetProperty("titulo").GetString()!, Tipo: c.GetProperty("tipo").GetString()!)).ToList();
        var datos = json.GetProperty("datos").EnumerateArray().ToList();
        var zona = json.TryGetProperty("periodo", out var p) && p.ValueKind == JsonValueKind.Object ? p.GetProperty("zona").GetString()! : zonaSinPeriodo;

        Assert.Equal(json.GetProperty("total").GetInt32(), datos.Count);   // el JSON se pidió con todas las filas: la hoja trae las mismas
        Assert.Equal(columnas.Select(c => c.Titulo), hoja.Fila(PrimeraFilaDeDatos - 1).Select(c => c.Valor));
        for (var i = 0; i < datos.Count; i++)
        {
            var fila = hoja.Fila(PrimeraFilaDeDatos + (uint)i);
            Assert.True(fila.Count == columnas.Count, $"{reporte}: la fila {i + 1} trae {fila.Count} celdas y debería traer {columnas.Count}.");
            for (var j = 0; j < columnas.Count; j++)
            {
                AssertCelda(fila[j], datos[i].TryGetProperty(columnas[j].Clave, out var v) ? v : default, columnas[j].Tipo, zona, $"{reporte} fila {i + 1} columna {columnas[j].Clave}");
            }
        }

        var totales = json.GetProperty("totales");
        var alFinal = PrimeraFilaDeDatos + (uint)datos.Count + 1;   // una fila en blanco separa los datos de los totales
        Assert.Empty(hoja.Fila(alFinal - 1));
        var conColumna = columnas.Select((c, i) => (c, i)).Where(x => totales.TryGetProperty(x.c.Clave, out _)).ToList();
        if (conColumna.Count > 0)
        {
            var fila = hoja.Fila(alFinal);
            foreach (var (c, i) in conColumna)
            {
                AssertCelda(fila[i], totales.GetProperty(c.Clave), c.Tipo, zona, $"{reporte} total {c.Clave}");
            }

            alFinal++;
        }

        foreach (var t in totales.EnumerateObject().Where(t => columnas.All(c => c.Clave != t.Name)))
        {
            var (titulo, tipo) = totalesDeclarados[t.Name];
            var fila = hoja.Fila(alFinal++);
            Assert.Equal(titulo, fila[0].Valor);
            AssertCelda(fila[1], t.Value, tipo, zona, $"{reporte} total {t.Name}");
        }
    }

    private static void AssertCelda(CeldaLeida celda, JsonElement esperado, string tipo, string zona, string donde)
    {
        Assert.False(celda.EsFormula, donde);
        if (esperado.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null || (esperado.ValueKind == JsonValueKind.String && esperado.GetString()!.Length == 0))
        {
            Assert.True(celda.Valor is null, $"{donde}: debía estar vacía y trae «{celda.Valor}».");
            return;
        }

        switch (tipo)
        {
            case "importe" or "costo" or "cantidad" or "porcentaje" or "entero":
                Assert.True(celda.Tipo == "n", $"{donde}: un número va como número y es «{celda.Tipo}».");
                Assert.True(celda.Numero == esperado.GetDecimal(), $"{donde}: {celda.Numero} y la pantalla dice {esperado.GetDecimal()}.");
                break;
            case "fecha":
                Assert.True(celda.Tipo == "n", donde);
                Assert.Equal(DateOnly.Parse(esperado.GetString()![..10], CultureInfo.InvariantCulture), DateOnly.FromDateTime(DateTime.FromOADate(double.Parse(celda.Valor!, CultureInfo.InvariantCulture))));
                break;
            case "fechaHora":
                Assert.True(celda.Tipo == "n", donde);
                var local = TimeZoneInfo.ConvertTime(DateTimeOffset.Parse(esperado.GetString()!, CultureInfo.InvariantCulture), TZConvert.GetTimeZoneInfo(zona)).DateTime;
                Assert.Equal(local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), DateTime.FromOADate(double.Parse(celda.Valor!, CultureInfo.InvariantCulture)).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                break;
            default:
                Assert.True(celda.Tipo == "inlineStr", $"{donde}: un texto va como cadena en línea y es «{celda.Tipo}».");
                Assert.True(celda.Prefijo, $"{donde}: el texto debe llevar quotePrefix.");
                Assert.Equal(TextoEsperado(esperado, tipo), celda.Valor);
                break;
        }
    }

    private static string TextoEsperado(JsonElement v, string tipo) =>
        tipo == "persona" && v.ValueKind == JsonValueKind.Object ? v.GetProperty("nombre").GetString()! : tipo == "logico" ? (v.GetBoolean() ? "Sí" : "No") : v.ValueKind == JsonValueKind.String ? v.GetString()! : v.GetRawText();

    /// <summary>Lo que el PDF debe mostrar de un valor: el mismo texto o el número con el formato de su tipo.</summary>
    public static string TextoDePdfEsperado(JsonElement v, string tipo, string zona)
    {
        if (v.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return string.Empty;
        }

        return tipo switch
        {
            "importe" => v.GetDecimal().ToString("#,##0.00", CultureInfo.InvariantCulture),
            "costo" => v.GetDecimal().ToString("#,##0.00##", CultureInfo.InvariantCulture),
            "cantidad" => v.GetDecimal().ToString("#,##0.####", CultureInfo.InvariantCulture),
            "porcentaje" => v.GetDecimal().ToString("0.00", CultureInfo.InvariantCulture) + "%",
            "entero" => v.GetDecimal().ToString("#,##0", CultureInfo.InvariantCulture),
            "fecha" => v.GetString()![..10],
            "fechaHora" => TimeZoneInfo.ConvertTime(DateTimeOffset.Parse(v.GetString()!, CultureInfo.InvariantCulture), TZConvert.GetTimeZoneInfo(zona)).DateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            _ => TextoEsperado(v, tipo),
        };
    }

    /// <summary>El PDF trae el título, las columnas, cada valor y cada total de la pantalla.</summary>
    public static void AssertPdfDiceLoDelJson(byte[] pdf, JsonElement json, IReadOnlyDictionary<string, (string Titulo, string Tipo)> totalesDeclarados, string tituloDelReporte, string zonaSinPeriodo = "UTC")
    {
        var texto = TextoDelPdf(pdf);
        var zona = json.TryGetProperty("periodo", out var p) && p.ValueKind == JsonValueKind.Object ? p.GetProperty("zona").GetString()! : zonaSinPeriodo;
        Assert.True(PdfContiene(texto, tituloDelReporte), $"El PDF no trae el título «{tituloDelReporte}».");
        var columnas = json.GetProperty("columnas").EnumerateArray().Select(c => (Clave: c.GetProperty("clave").GetString()!, Titulo: c.GetProperty("titulo").GetString()!, Tipo: c.GetProperty("tipo").GetString()!)).ToList();
        foreach (var c in columnas)
        {
            Assert.True(PdfContiene(texto, c.Titulo), $"El PDF no trae la columna «{c.Titulo}».");
        }

        foreach (var fila in json.GetProperty("datos").EnumerateArray())
        {
            foreach (var c in columnas)
            {
                var esperado = TextoDePdfEsperado(fila.TryGetProperty(c.Clave, out var v) ? v : default, c.Tipo, zona);
                Assert.True(esperado.Length == 0 || PdfContiene(texto, esperado), $"El PDF no trae «{esperado}» de {c.Clave}.");
            }
        }

        foreach (var t in json.GetProperty("totales").EnumerateObject())
        {
            var tipo = columnas.FirstOrDefault(c => c.Clave == t.Name).Tipo ?? totalesDeclarados[t.Name].Tipo;
            var esperado = TextoDePdfEsperado(t.Value, tipo, zona);
            Assert.True(esperado.Length == 0 || PdfContiene(texto, esperado), $"El PDF no trae el total «{esperado}» de {t.Name}.");
            if (columnas.All(c => c.Clave != t.Name))
            {
                Assert.True(PdfContiene(texto, totalesDeclarados[t.Name].Titulo), $"El PDF no trae el título del total {t.Name}.");
            }
        }
    }
}
