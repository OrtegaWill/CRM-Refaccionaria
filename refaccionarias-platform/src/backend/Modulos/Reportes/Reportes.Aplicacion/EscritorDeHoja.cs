using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>
/// Hoja de cálculo (SPEC-REP-001 §6.1 punto 4, PS-44), escrita en flujo con <c>DocumentFormat.OpenXml</c>: nunca se tiene más de una fila en memoria. <b>Ninguna celda es una fórmula:</b> todo texto es una cadena
/// en línea con el estilo <c>quotePrefix</c> (un nombre que empieza con <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, tabulador o retorno se ve tal cual y sigue siendo texto al editarlo), y el archivo no lleva
/// elementos de fórmula, vínculos externos ni macros. Los importes son números con formato; las fechas, números de fecha en la hora local de la sucursal; los códigos, texto.
/// </summary>
public sealed class EscritorDeHoja : IEscritorDeArchivo
{
    private const uint Texto = 1;
    private const uint Importe = 2;
    private const uint Costo = 3;
    private const uint Cantidad = 4;
    private const uint Entero = 5;
    private const uint Porcentaje = 6;
    private const uint Fecha = 7;
    private const uint FechaHora = 8;
    private const uint Negrita = 9;
    private const uint Titulo = 10;

    private readonly Stream destino;
    private SpreadsheetDocument? documento;
    private OpenXmlWriter? escritor;
    private IReadOnlyList<ColumnaDeReporte> columnas = [];
    private EncabezadoDeArchivo encabezado = null!;
    private uint fila;
    private bool terminado;

    public EscritorDeHoja(Stream destino)
    {
        ArgumentNullException.ThrowIfNull(destino);
        this.destino = destino;
    }

    public string TipoDeContenido => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public string Extension => "xlsx";

    public void Iniciar(EncabezadoDeArchivo encabezado, IReadOnlyList<ColumnaDeReporte> columnas)
    {
        ArgumentNullException.ThrowIfNull(encabezado);
        ArgumentNullException.ThrowIfNull(columnas);
        this.encabezado = encabezado;
        this.columnas = columnas;
        documento = SpreadsheetDocument.Create(destino, SpreadsheetDocumentType.Workbook, autoSave: true);
        var libro = documento.AddWorkbookPart();
        var estilos = libro.AddNewPart<WorkbookStylesPart>();
        estilos.Stylesheet = Estilos();
        var hoja = libro.AddNewPart<WorksheetPart>();
        var datos = libro.AddNewPart<WorksheetPart>();
        EscribirDatosDelReporte(datos);
        libro.Workbook = new Workbook(new Sheets(
            new Sheet { Id = libro.GetIdOfPart(hoja), SheetId = 1, Name = "Reporte" },
            new Sheet { Id = libro.GetIdOfPart(datos), SheetId = 2, Name = "Datos del reporte" }));
        libro.Workbook.Save();

        escritor = OpenXmlWriter.Create(hoja);
        escritor.WriteStartElement(new Worksheet());
        var encabezadoFijo = 7u;
        escritor.WriteStartElement(new SheetViews());
        escritor.WriteStartElement(new SheetView { WorkbookViewId = 0 });
        escritor.WriteElement(new Pane { VerticalSplit = encabezadoFijo, TopLeftCell = $"A{encabezadoFijo + 1}", ActivePane = PaneValues.BottomLeft, State = PaneStateValues.Frozen });
        escritor.WriteEndElement();
        escritor.WriteEndElement();
        escritor.WriteStartElement(new Columns());
        for (var i = 0; i < columnas.Count; i++)
        {
            escritor.WriteElement(new Column { Min = (uint)(i + 1), Max = (uint)(i + 1), Width = Ancho(columnas[i]), CustomWidth = true });
        }

        escritor.WriteEndElement();
        escritor.WriteStartElement(new SheetData());

        Fila([(encabezado.Titulo, Titulo)]);
        Fila([(string.Join(" · ", new[] { encabezado.Empresa, encabezado.Sucursal }.Where(x => x.Length > 0)), Texto)]);
        Fila([($"Periodo: {encabezado.Periodo}", Texto)]);
        Fila([($"Filtros: {(encabezado.Filtros.Count == 0 ? "ninguno" : string.Join("; ", encabezado.Filtros.Select(f => $"{f.Nombre}: {f.Valor}")))}", Texto)]);
        Fila([($"Generado por {encabezado.GeneradoPor} el {ValoresDeArchivo.Fecha(encabezado.GeneradoEn, encabezado.Zona, true)?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} ({encabezado.Zona})", Texto)]);
        Fila([]);
        Fila([.. columnas.Select(c => ((string?)c.Titulo, Negrita))]);
    }

    public void Filas(IReadOnlyList<IReadOnlyDictionary<string, object?>> filas)
    {
        ArgumentNullException.ThrowIfNull(filas);
        foreach (var f in filas)
        {
            EscribirFila(columnas.Select(c => Celda(f.GetValueOrDefault(c.Clave), c.Tipo)).ToList());
        }
    }

    public void Terminar(IReadOnlyList<TotalParaArchivo> totales, IReadOnlyList<AvisoDeReporte> avisos)
    {
        ArgumentNullException.ThrowIfNull(totales);
        ArgumentNullException.ThrowIfNull(avisos);
        Fila([]);
        var delaColumna = totales.Where(t => columnas.Any(c => c.Clave == t.Clave)).ToList();
        if (delaColumna.Count > 0)
        {
            EscribirFila(columnas.Select((c, i) => totales.FirstOrDefault(t => t.Clave == c.Clave) is { } t ? Celda(t.Valor, t.Tipo) : (i == 0 ? Celda("Totales", "texto", Negrita) : Celda(null, "texto"))).ToList());
        }

        foreach (var t in totales.Where(t => !delaColumna.Contains(t)))
        {
            EscribirFila([Celda(t.Titulo, "texto", Negrita), Celda(t.Valor, t.Tipo)]);
        }

        foreach (var a in avisos)
        {
            Fila([($"Aviso: {a.Mensaje}", Texto)]);
        }

        escritor!.WriteEndElement();   // SheetData
        escritor.WriteEndElement();    // Worksheet
        escritor.Close();
        escritor = null;
        documento!.Dispose();
        documento = null;
        terminado = true;
    }

    public ValueTask DisposeAsync()
    {
        if (!terminado)
        {
            escritor?.Dispose();
            documento?.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    private void Fila(IReadOnlyList<(string? Texto, uint Estilo)> celdas) =>
        EscribirFila([.. celdas.Select(c => Celda(c.Texto, "texto", c.Estilo))]);

    private void EscribirFila(List<Cell> celdas)
    {
        fila++;
        escritor!.WriteStartElement(new Row { RowIndex = fila });
        for (var i = 0; i < celdas.Count; i++)
        {
            celdas[i].CellReference = Referencia(i, fila);
            escritor.WriteElement(celdas[i]);
        }

        escritor.WriteEndElement();
    }

    /// <summary>Nunca produce una fórmula: texto como cadena en línea con <c>quotePrefix</c>; números y fechas como número con formato.</summary>
    private Cell Celda(object? valor, string tipo, uint? estilo = null)
    {
        if (valor is null || (valor is string v && v.Length == 0))
        {
            return new Cell { StyleIndex = estilo ?? Texto };
        }

        if (ValoresDeArchivo.EsNumerico(tipo) && ValoresDeArchivo.Numero(valor) is { } n)
        {
            return new Cell { DataType = CellValues.Number, CellValue = new CellValue(n.ToString(CultureInfo.InvariantCulture)), StyleIndex = estilo ?? tipo switch { "importe" => Importe, "costo" => Costo, "cantidad" => Cantidad, "porcentaje" => Porcentaje, _ => Entero } };
        }

        if (tipo is "fecha" or "fechaHora" && ValoresDeArchivo.Fecha(valor, encabezado.Zona, tipo == "fechaHora") is { } f)
        {
            return new Cell { DataType = CellValues.Number, CellValue = new CellValue(f.ToOADate().ToString("R", CultureInfo.InvariantCulture)), StyleIndex = estilo ?? (tipo == "fecha" ? Fecha : FechaHora) };
        }

        var texto = ValoresDeArchivo.Limpiar(ValoresDeArchivo.Texto(valor, tipo, encabezado.Zona));
        return new Cell { DataType = CellValues.InlineString, InlineString = new InlineString(new Text(texto) { Space = SpaceProcessingModeValues.Preserve }), StyleIndex = estilo ?? Texto };
    }

    private static string Referencia(int columna, uint fila)
    {
        var letras = string.Empty;
        for (var n = columna + 1; n > 0; n = (n - 1) / 26)
        {
            letras = (char)('A' + ((n - 1) % 26)) + letras;
        }

        return letras + fila.ToString(CultureInfo.InvariantCulture);
    }

    private static double Ancho(ColumnaDeReporte c) => c.Tipo switch { "texto" or "persona" => 28, "fechaHora" => 20, "fecha" => 12, "codigo" => 16, _ => 15 };

    private void EscribirDatosDelReporte(WorksheetPart parte)
    {
        var datos = new SheetData();
        uint r = 0;
        void Agregar(string a, string b)
        {
            r++;
            datos.Append(new Row(Texto2(a, "A", r), Texto2(b, "B", r)) { RowIndex = r });
        }

        Agregar("Reporte", encabezado.Titulo);
        Agregar("Empresa", encabezado.Empresa);
        Agregar("Sucursal", encabezado.Sucursal);
        Agregar("Periodo", encabezado.Periodo);
        foreach (var (nombre, valor) in encabezado.Filtros)
        {
            Agregar(nombre, valor);
        }

        Agregar("Generado por", encabezado.GeneradoPor);
        parte.Worksheet = new Worksheet(datos);
        parte.Worksheet.Save();
    }

    private static Cell Texto2(string texto, string columna, uint fila) =>
        new() { CellReference = columna + fila.ToString(CultureInfo.InvariantCulture), DataType = CellValues.InlineString, StyleIndex = Texto, InlineString = new InlineString(new Text(ValoresDeArchivo.Limpiar(texto)) { Space = SpaceProcessingModeValues.Preserve }) };

    private static Stylesheet Estilos()
    {
        static NumberingFormat Formato(uint id, string codigo) => new() { NumberFormatId = id, FormatCode = codigo };
        static CellFormat Xf(uint formato, uint fuente = 0, bool prefijo = false) =>
            new() { NumberFormatId = formato, FontId = fuente, FillId = 0, BorderId = 0, FormatId = 0, ApplyNumberFormat = true, ApplyFont = fuente != 0, QuotePrefix = prefijo ? true : null };

        return new Stylesheet(
            new NumberingFormats(Formato(164, "#,##0.00##"), Formato(165, "#,##0.####"), Formato(166, "0.00\"%\""), Formato(167, "yyyy\\-mm\\-dd"), Formato(168, "yyyy\\-mm\\-dd\\ hh:mm:ss")),
            new Fonts(
                new Font(new FontSize { Val = 11 }, new FontName { Val = "Calibri" }),
                new Font(new Bold(), new FontSize { Val = 11 }, new FontName { Val = "Calibri" }),
                new Font(new Bold(), new FontSize { Val = 14 }, new FontName { Val = "Calibri" })),
            new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }), new Fill(new PatternFill { PatternType = PatternValues.Gray125 })),
            new Borders(new Border()),
            new CellStyleFormats(new CellFormat()),
            new CellFormats(
                Xf(0),                    // 0 predeterminado
                Xf(49, 0, true),          // 1 texto, con quotePrefix
                Xf(4),                    // 2 importe #,##0.00
                Xf(164),                  // 3 costo
                Xf(165),                  // 4 cantidad
                Xf(3),                    // 5 entero
                Xf(166),                  // 6 porcentaje
                Xf(167),                  // 7 fecha
                Xf(168),                  // 8 fecha y hora
                Xf(49, 1, true),          // 9 negrita
                Xf(49, 2, true)));        // 10 título
    }
}
