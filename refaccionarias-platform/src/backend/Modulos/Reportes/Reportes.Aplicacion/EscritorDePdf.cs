using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using Plataforma.Compartido.Pdf;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>
/// PDF del reporte (SPEC-REP-001 §6.1 punto 4, DEC-154): PDFsharp y MigraDoc, tamaño carta, horizontal con más de seis columnas, encabezado de la tabla repetido en cada página y «Página n de m».
/// Usa la tipografía incluida (<see cref="TipografiaDelPdf"/>). El límite de filas de un PDF (<c>rep.filas_maximas_pdf</c>) permite armarlo completo en memoria.
/// </summary>
public sealed class EscritorDePdf : IEscritorDeArchivo
{
    private readonly Stream destino;
    private readonly Document documento = new();
    private IReadOnlyList<ColumnaDeReporte> columnas = [];
    private EncabezadoDeArchivo encabezado = null!;
    private Table tabla = null!;
    private Section seccion = null!;
    private Unit[] anchos = [];

    public EscritorDePdf(Stream destino)
    {
        ArgumentNullException.ThrowIfNull(destino);
        this.destino = destino;
    }

    public string TipoDeContenido => "application/pdf";

    public string Extension => "pdf";

    public void Iniciar(EncabezadoDeArchivo encabezado, IReadOnlyList<ColumnaDeReporte> columnas)
    {
        ArgumentNullException.ThrowIfNull(encabezado);
        ArgumentNullException.ThrowIfNull(columnas);
        this.encabezado = encabezado;
        this.columnas = columnas;
        TipografiaDelPdf.Registrar();
        var normal = documento.Styles[StyleNames.Normal]!;
        normal.Font.Name = TipografiaDelPdf.Familia;
        normal.Font.Size = columnas.Count > 6 ? 7 : 9;
        seccion = documento.AddSection();
        seccion.PageSetup.PageFormat = PageFormat.Letter;
        seccion.PageSetup.Orientation = columnas.Count > 6 ? Orientation.Landscape : Orientation.Portrait;
        seccion.PageSetup.LeftMargin = seccion.PageSetup.RightMargin = Unit.FromCentimeter(1.5);
        seccion.PageSetup.TopMargin = Unit.FromCentimeter(1.5);
        seccion.PageSetup.BottomMargin = Unit.FromCentimeter(1.8);

        var pie = seccion.Footers.Primary.AddParagraph();
        pie.Format.Alignment = ParagraphAlignment.Right;
        pie.Format.Font.Size = 8;
        pie.AddText("Página ");
        pie.AddPageField();
        pie.AddText(" de ");
        pie.AddNumPagesField();

        Linea(encabezado.Titulo, 13, true);
        Linea(string.Join(" · ", new[] { encabezado.Empresa, encabezado.Sucursal }.Where(x => x.Length > 0)), 9, false);
        Linea($"Periodo: {Texto(encabezado.Periodo)}", 9, false);
        Linea($"Filtros: {(encabezado.Filtros.Count == 0 ? "ninguno" : string.Join("; ", encabezado.Filtros.Select(f => $"{Texto(f.Nombre)}: {Texto(f.Valor)}")))}", 9, false);
        Linea($"Generado por {Texto(encabezado.GeneradoPor)} el {ValoresDeArchivo.Fecha(encabezado.GeneradoEn, encabezado.Zona, true)?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} ({encabezado.Zona})", 8, false);

        // PageWidth solo vale si se fijó a mano: con el formato carta se pide el tamaño de la hoja y se gira si es horizontal.
        PageSetup.GetPageSize(PageFormat.Letter, out var anchoDeHoja, out var altoDeHoja);
        var ancho = (columnas.Count > 6 ? altoDeHoja : anchoDeHoja).Centimeter - 3.0;
        var pesos = columnas.Select(c => c.Tipo is "texto" or "persona" ? 2.2 : c.Tipo == "fechaHora" ? 1.6 : 1.0).ToArray();
        anchos = [.. pesos.Select(p => Unit.FromCentimeter(ancho * p / pesos.Sum()))];
        tabla = seccion.AddTable();
        tabla.Format.SpaceBefore = Unit.FromPoint(6);
        tabla.Borders.Width = 0.25;
        tabla.Borders.Color = Colors.Gray;
        tabla.Rows.LeftIndent = 0;
        foreach (var a in anchos)
        {
            _ = tabla.AddColumn(a);
        }

        var cabecera = tabla.AddRow();
        cabecera.HeadingFormat = true;
        cabecera.Format.Font.Bold = true;
        cabecera.Shading.Color = Colors.LightGray;
        for (var i = 0; i < columnas.Count; i++)
        {
            Poner(cabecera.Cells[i], columnas[i].Titulo, columnas[i].Tipo);
        }
    }

    public void Filas(IReadOnlyList<IReadOnlyDictionary<string, object?>> filas)
    {
        ArgumentNullException.ThrowIfNull(filas);
        foreach (var f in filas)
        {
            var r = tabla.AddRow();
            for (var i = 0; i < columnas.Count; i++)
            {
                Poner(r.Cells[i], Formatear(f.GetValueOrDefault(columnas[i].Clave), columnas[i].Tipo), columnas[i].Tipo);
            }
        }
    }

    public void Terminar(IReadOnlyList<TotalParaArchivo> totales, IReadOnlyList<AvisoDeReporte> avisos)
    {
        ArgumentNullException.ThrowIfNull(totales);
        ArgumentNullException.ThrowIfNull(avisos);
        var delaColumna = totales.Where(t => columnas.Any(c => c.Clave == t.Clave)).ToList();
        if (delaColumna.Count > 0)
        {
            var r = tabla.AddRow();
            r.Format.Font.Bold = true;
            r.Shading.Color = Colors.WhiteSmoke;
            for (var i = 0; i < columnas.Count; i++)
            {
                var t = totales.FirstOrDefault(x => x.Clave == columnas[i].Clave);
                Poner(r.Cells[i], t is null ? (i == 0 ? "Totales" : string.Empty) : Formatear(t.Valor, t.Tipo), columnas[i].Tipo);
            }
        }

        foreach (var t in totales.Where(t => !delaColumna.Contains(t)))
        {
            Linea($"{Texto(t.Titulo)}: {Formatear(t.Valor, t.Tipo)}", 9, true);
        }

        foreach (var a in avisos)
        {
            Linea($"Aviso: {Texto(a.Mensaje)}", 8, false);
        }

        var renderizador = new PdfDocumentRenderer { Document = documento };
        renderizador.RenderDocument();
        renderizador.PdfDocument.Info.Title = ValoresDeArchivo.Limpiar(encabezado.Titulo);
        renderizador.PdfDocument.Save(destino, false);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static string Texto(string? t) => ValoresDeArchivo.Limpiar(t);

    private void Linea(string texto, int tamano, bool negrita)
    {
        var p = seccion.AddParagraph(Texto(texto));
        p.Format.Font.Size = tamano;
        p.Format.Font.Bold = negrita;
    }

    private string Formatear(object? valor, string tipo)
    {
        if (valor is null)
        {
            return string.Empty;
        }

        if (ValoresDeArchivo.EsNumerico(tipo) && ValoresDeArchivo.Numero(valor) is { } n)
        {
            return tipo switch
            {
                "entero" => n.ToString("#,##0", CultureInfo.InvariantCulture),
                "cantidad" => n.ToString("#,##0.####", CultureInfo.InvariantCulture),
                "porcentaje" => n.ToString("0.00", CultureInfo.InvariantCulture) + "%",
                "costo" => n.ToString("#,##0.00##", CultureInfo.InvariantCulture),
                _ => n.ToString("#,##0.00", CultureInfo.InvariantCulture),
            };
        }

        return ValoresDeArchivo.Texto(valor, tipo, encabezado.Zona);
    }

    private static void Poner(Cell celda, string texto, string tipo)
    {
        celda.Format.Alignment = ValoresDeArchivo.EsNumerico(tipo) ? ParagraphAlignment.Right : ParagraphAlignment.Left;
        celda.VerticalAlignment = VerticalAlignment.Center;
        _ = celda.AddParagraph(ValoresDeArchivo.Limpiar(texto));
    }
}
