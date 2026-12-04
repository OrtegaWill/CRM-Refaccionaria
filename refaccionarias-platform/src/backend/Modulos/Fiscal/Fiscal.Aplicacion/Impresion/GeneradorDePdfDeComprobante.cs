using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using Plataforma.Compartido.Pdf;

namespace Plataforma.Fiscal.Aplicacion.Impresion;

/// <summary>Lo que lleva el PDF: el XML timbrado leído, el estado y el ambiente del comprobante y los folios de venta que copia FIS (<c>fis_comprobante_documento</c>).</summary>
public sealed record DatosDeImpresion(CfdiImpreso Cfdi, string Estado, string Ambiente, IReadOnlyList<string> FoliosDeVenta);

/// <summary>
/// Representación impresa del CFDI (SPEC-FIS-001 §6.1 punto 16; DEC-154: PDFsharp y MigraDoc con la tipografía incluida). Tamaño carta, generada al pedirla y sin guardarse. Contenido mínimo de
/// la regla 2.7.1.7 y del art. 29-A, más sellos, forma, método, uso, relación y folio de la venta. «CANCELADO» y «SIN VALIDEZ FISCAL» van en el encabezado, que se repite en cada página.
/// Sin código QR mientras no se apruebe su biblioteca (T3): el folio fiscal impreso cumple la regla.
/// </summary>
public static class GeneradorDePdfDeComprobante
{
    public const string Leyenda = "Este documento es una representación impresa de un CFDI";
    public const string MarcaCancelado = "CANCELADO";
    public const string MarcaSinValidez = "SIN VALIDEZ FISCAL";
    public const string AmbienteDeProduccion = "produccion";
    public const string EstadoCancelado = "cancelado";

    public static byte[] Generar(DatosDeImpresion datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        TipografiaDelPdf.Registrar();
        var renderizador = new PdfDocumentRenderer { Document = Construir(datos) };
        renderizador.RenderDocument();
        renderizador.PdfDocument.Info.Title = $"CFDI {datos.Cfdi.Timbre.Uuid}";
        using var salida = new MemoryStream();
        renderizador.PdfDocument.Save(salida, false);
        return salida.ToArray();
    }

    /// <summary>Las marcas del encabezado, que salen en cada página.</summary>
    public static IReadOnlyList<string> Marcas(DatosDeImpresion datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var marcas = new List<string>();
        if (datos.Estado == EstadoCancelado)
        {
            marcas.Add(MarcaCancelado);
        }

        if (datos.Ambiente != AmbienteDeProduccion)
        {
            marcas.Add(MarcaSinValidez);
        }

        return marcas;
    }

    /// <summary>Todo el texto del documento, encabezado incluido, en el orden en que sale. Sirve para comprobar el contenido sin leer el PDF.</summary>
    public static IReadOnlyList<string> Textos(DatosDeImpresion datos)
    {
        var textos = new List<string>();
        void Recorrer(DocumentObject objeto)
        {
            switch (objeto)
            {
                case Paragraph p:
                    textos.Add(string.Concat(p.Elements.OfType<Text>().Select(t => t.Content)));
                    break;
                case Table t:
                    foreach (var fila in t.Rows.OfType<Row>())
                    {
                        foreach (var celda in fila.Cells.OfType<Cell>())
                        {
                            foreach (var hijo in celda.Elements.OfType<DocumentObject>())
                            {
                                Recorrer(hijo);
                            }
                        }
                    }

                    break;
            }
        }

        foreach (var seccion in Construir(datos).Sections.OfType<Section>())
        {
            foreach (var elemento in seccion.Headers.Primary.Elements.OfType<DocumentObject>())
            {
                Recorrer(elemento);
            }

            foreach (var elemento in seccion.Elements.OfType<DocumentObject>())
            {
                Recorrer(elemento);
            }
        }

        return textos;
    }

    public static Document Construir(DatosDeImpresion datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var c = datos.Cfdi;
        var t = c.Timbre;
        var documento = new Document();
        documento.Info.Title = $"CFDI {t.Uuid}";
        var normal = documento.Styles[StyleNames.Normal]!;
        normal.Font.Name = TipografiaDelPdf.Familia;
        normal.Font.Size = 8;
        var seccion = documento.AddSection();
        seccion.PageSetup.PageFormat = PageFormat.Letter;
        seccion.PageSetup.LeftMargin = seccion.PageSetup.RightMargin = Unit.FromCentimeter(1.5);
        seccion.PageSetup.TopMargin = Unit.FromCentimeter(2.5);
        seccion.PageSetup.BottomMargin = Unit.FromCentimeter(1.5);
        seccion.PageSetup.HeaderDistance = Unit.FromCentimeter(0.8);

        foreach (var marca in Marcas(datos))
        {
            var p = seccion.Headers.Primary.AddParagraph(marca);
            p.Format.Alignment = ParagraphAlignment.Center;
            p.Format.Font.Size = 14;
            p.Format.Font.Bold = true;
            p.Format.Font.Color = Colors.DarkRed;
        }

        Linea(seccion, $"CFDI de {Tipo(c.TipoDeComprobante)}{SerieYFolio(c)}", 14, true);
        Linea(seccion, $"Folio fiscal: {t.Uuid}", 10, true);

        Titulo(seccion, "Emisor");
        Linea(seccion, c.EmisorNombre, 9, true);
        Linea(seccion, $"RFC: {c.EmisorRfc}    Régimen fiscal: {c.EmisorRegimen}    Lugar de expedición: {c.LugarExpedicion}", 8, false);

        Titulo(seccion, "Receptor");
        Linea(seccion, c.ReceptorNombre, 9, true);
        Linea(seccion, $"RFC: {c.ReceptorRfc}    Régimen fiscal: {c.ReceptorRegimen}    Domicilio fiscal: {c.ReceptorDomicilio}    Uso del CFDI: {c.UsoCfdi}", 8, false);

        Titulo(seccion, "Comprobante");
        Linea(seccion, $"Fecha y hora de emisión: {c.Fecha}    Fecha y hora de certificación: {t.FechaTimbrado}", 8, false);
        Linea(seccion, $"No. de certificado del emisor: {c.NoCertificado}    No. de certificado del SAT: {t.NoCertificadoSat}    RFC del proveedor de certificación: {t.RfcProvCertif}", 8, false);
        Linea(seccion, $"Forma de pago: {c.FormaPago ?? "-"}    Método de pago: {c.MetodoPago ?? "-"}    Moneda: {c.Moneda}{(c.TipoCambio is { } tc ? $"    Tipo de cambio: {tc}" : string.Empty)}    Exportación: {c.Exportacion}", 8, false);
        if (datos.FoliosDeVenta.Count > 0)
        {
            Linea(seccion, $"Folio de la venta: {string.Join(", ", datos.FoliosDeVenta)}", 8, false);
        }

        if (c.InformacionGlobal is { } g)
        {
            Linea(seccion, $"Información global: periodicidad {g.Periodicidad}, meses {g.Meses}, año {g.Anio}", 8, false);
        }

        foreach (var r in c.Relaciones)
        {
            Linea(seccion, $"CFDI relacionados (tipo de relación {r.TipoRelacion}): {string.Join(", ", r.Uuids)}", 8, false);
        }

        Conceptos(seccion, c.Conceptos);

        Totales(seccion, "Subtotal", c.SubTotal, c.Moneda).Format.SpaceBefore = Unit.FromPoint(6);
        if (c.Descuento is { } descuento)
        {
            _ = Totales(seccion, "Descuento", descuento, c.Moneda);
        }

        foreach (var i in c.Impuestos)
        {
            var etiqueta = $"{(i.Clase == "Traslado" ? "Impuesto trasladado" : "Impuesto retenido")} {i.Impuesto}{(i.TipoFactor is { } f ? $" {f}" : string.Empty)}{(i.TasaOCuota is { } tasa ? $" {tasa}" : string.Empty)}";
            _ = Totales(seccion, etiqueta, i.Importe ?? "-", c.Moneda);
        }

        var total = Totales(seccion, "Total", c.Total, c.Moneda);
        total.Format.Font.Bold = true;
        total.Format.Font.Size = 10;

        Bloque(seccion, "Sello digital del CFDI", t.SelloCfd);
        Bloque(seccion, "Sello digital del SAT", t.SelloSat);
        Bloque(seccion, "Cadena original del complemento de certificación digital del SAT", t.CadenaOriginal);

        var leyenda = Linea(seccion, Leyenda, 9, true);
        leyenda.Format.SpaceBefore = Unit.FromPoint(10);
        leyenda.Format.Alignment = ParagraphAlignment.Center;
        return documento;
    }

    private static string Tipo(string tipo) => tipo switch
    {
        "I" => "Ingreso",
        "E" => "Egreso",
        "T" => "Traslado",
        "P" => "Pago",
        "N" => "Nómina",
        _ => tipo,
    };

    private static string SerieYFolio(CfdiImpreso c) =>
        (c.Serie, c.Folio) switch
        {
            ({ } s, { } f) => $" {s}-{f}",
            (null, { } f) => $" {f}",
            ({ } s, null) => $" {s}",
            _ => string.Empty,
        };

    private static void Conceptos(Section seccion, IReadOnlyList<ConceptoImpreso> conceptos)
    {
        var tabla = seccion.AddTable();
        tabla.Format.SpaceBefore = Unit.FromPoint(8);
        tabla.Borders.Width = 0.25;
        tabla.Borders.Color = Colors.Gray;
        double[] anchos = [1.8, 1.9, 1.4, 1.3, 4.9, 2.1, 1.7, 2.2, 1.2];
        foreach (var ancho in anchos)
        {
            _ = tabla.AddColumn(Unit.FromCentimeter(ancho));
        }

        string[] titulos = ["Clave SAT", "No. ident.", "Cantidad", "Unidad", "Descripción", "Valor unitario", "Descuento", "Importe", "Obj. imp."];
        var cabecera = tabla.AddRow();
        cabecera.HeadingFormat = true;
        cabecera.Shading.Color = Colors.LightGray;
        for (var i = 0; i < titulos.Length; i++)
        {
            Celda(cabecera, i, titulos[i], i is 2 or 5 or 6 or 7, true);
        }

        foreach (var c in conceptos)
        {
            var fila = tabla.AddRow();
            Celda(fila, 0, c.ClaveProdServ, false, false);
            Celda(fila, 1, c.NoIdentificacion ?? string.Empty, false, false);
            Celda(fila, 2, c.Cantidad, true, false);
            Celda(fila, 3, c.Unidad is { } u ? $"{c.ClaveUnidad} {u}" : c.ClaveUnidad, false, false);
            Celda(fila, 4, c.Descripcion, false, false);
            Celda(fila, 5, c.ValorUnitario, true, false);
            Celda(fila, 6, c.Descuento ?? string.Empty, true, false);
            Celda(fila, 7, c.Importe, true, false);
            Celda(fila, 8, c.ObjetoImp, false, false);
        }
    }

    private static void Titulo(Section seccion, string texto)
    {
        var p = Linea(seccion, texto, 9, true);
        p.Format.SpaceBefore = Unit.FromPoint(6);
        p.Format.Borders.Bottom.Width = 0.5;
    }

    private static void Bloque(Section seccion, string titulo, string valor)
    {
        Linea(seccion, titulo, 8, true).Format.SpaceBefore = Unit.FromPoint(6);

        // Los sellos y la cadena no traen espacios y MigraDoc no parte una palabra: se cortan en renglones fijos. El texto no cambia (los saltos no son parte del valor).
        var p = seccion.AddParagraph();
        p.Format.Font.Size = 6;
        for (var i = 0; i < valor.Length; i += CaracteresPorRenglon)
        {
            if (i > 0)
            {
                p.AddLineBreak();
            }

            _ = p.AddText(valor.Substring(i, Math.Min(CaracteresPorRenglon, valor.Length - i)));
        }
    }

    private const int CaracteresPorRenglon = 120;

    private static Paragraph Linea(Section seccion, string texto, double tamano, bool negrita)
    {
        var p = seccion.AddParagraph(texto);
        p.Format.Font.Size = tamano;
        p.Format.Font.Bold = negrita;
        return p;
    }

    private static Paragraph Totales(Section seccion, string etiqueta, string monto, string moneda)
    {
        var p = seccion.AddParagraph($"{etiqueta}: {monto} {moneda}");
        p.Format.Alignment = ParagraphAlignment.Right;
        return p;
    }

    /// <summary>Caracteres de una palabra que caben en la columna más angosta de conceptos a 7 puntos (revisión de IT-090).</summary>
    public const int CaracteresPorPalabraEnCelda = 10;

    /// <summary>
    /// Parte en trozos de <see cref="CaracteresPorPalabraEnCelda"/> las palabras más largas, para que una clave sin espacios (por ejemplo en <c>NoIdentificacion</c>) no se encime en la
    /// celda vecina: MigraDoc no parte palabras. Las palabras cortas y los espacios no cambian; unidos, los trozos son el texto original.
    /// </summary>
    public static IReadOnlyList<string> Trozos(string texto)
    {
        var trozos = new List<string>();
        var actual = new System.Text.StringBuilder();
        var palabra = 0;
        foreach (var ch in texto)
        {
            palabra = char.IsWhiteSpace(ch) ? 0 : palabra + 1;
            if (palabra > CaracteresPorPalabraEnCelda)
            {
                trozos.Add(actual.ToString());
                _ = actual.Clear();
                palabra = 1;
            }

            _ = actual.Append(ch);
        }

        trozos.Add(actual.ToString());
        return trozos;
    }

    private static void Celda(Row fila, int indice, string texto, bool derecha, bool negrita)
    {
        var p = fila.Cells[indice].AddParagraph();
        var trozos = Trozos(texto);
        for (var i = 0; i < trozos.Count; i++)
        {
            if (i > 0)
            {
                _ = p.AddLineBreak();
            }

            _ = p.AddText(trozos[i]);
        }

        p.Format.Font.Bold = negrita;
        p.Format.Font.Size = 7;
        if (derecha)
        {
            p.Format.Alignment = ParagraphAlignment.Right;
        }
    }
}
