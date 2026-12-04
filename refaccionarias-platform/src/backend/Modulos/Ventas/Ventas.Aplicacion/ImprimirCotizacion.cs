using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using Plataforma.Compartido;
using Plataforma.Compartido.Pdf;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>Lo que lleva el PDF además de la cotización guardada. Todo opcional salvo la cotización: lo que no se conoce se omite.</summary>
public sealed record DatosDelPdf(CotizacionDetalle Cotizacion, DateOnly FechaLocal, string? Sucursal, string? UnidadIdentificador, string? UnidadDescripcion, EncabezadoDelNegocio Encabezado);

public sealed record ArchivoPdf(string NombreDeArchivo, byte[] Contenido);

/// <summary>
/// El PDF de una cotización (SPEC-VEN-002 §5.1, «Imprimir»; DEC-154: PDFsharp y MigraDoc 6 con la tipografía incluida). Se arma del objeto guardado, nunca de precios actuales, con la
/// misma visibilidad que la consulta (una ajena sin <c>ven.cotizacion.consultar_todas</c> no existe). No lleva costo ni margen: el objeto guardado no los tiene.
/// </summary>
public sealed class ImprimirCotizacion(ConsultarCotizaciones consulta, IContextoOperacion contexto, ISucursales sucursales, IUnidades unidades, IZonaDeLaSucursal zona, IEncabezadoDelNegocio encabezado)
{
    public async Task<Resultado<ArchivoPdf>> GenerarAsync(Guid id, CancellationToken cancelacion)
    {
        var c = await consulta.ObtenerAsync(id, cancelacion);
        if (c is null)
        {
            return Resultado.Fallo<ArchivoPdf>(ErroresVentas.NoExiste("La cotización"));
        }

        var sesion = contexto.SesionRequerida;
        var sucursal = await sucursales.ConsultarAsync(sesion.EmpresaId, sesion.SucursalId, cancelacion);
        UnidadResumen? unidad = c.UnidadId is { } u ? await unidades.ObtenerAsync(sesion.EmpresaId, u, cancelacion) : null;
        var datos = new DatosDelPdf(
            c, await zona.FechaLocalAsync(c.CreadaEn, cancelacion), sucursal?.Nombre, unidad?.Identificador, unidad?.Descripcion, await encabezado.ObtenerAsync(sesion.EmpresaId, cancelacion));
        var nombre = new string([.. c.Folio.Where(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')]);
        return Resultado.Correcto(new ArchivoPdf($"cotizacion-{nombre}.pdf", GeneradorDePdfDeCotizacion.Generar(datos)));
    }
}

/// <summary>Arma el documento de MigraDoc y lo convierte en PDF. Sin servicios ni reloj: solo depende de lo que recibe.</summary>
public static class GeneradorDePdfDeCotizacion
{
    private static readonly CultureInfo Cultura = CultureInfo.InvariantCulture;

    /// <summary>El impuesto y su tasa una sola vez: si el nombre ya trae la tasa (por ejemplo «IVA 16 %»), no se repite.</summary>
    public static string EtiquetaDeImpuesto(string nombre, decimal tasa)
    {
        ArgumentNullException.ThrowIfNull(nombre);
        var cifra = tasa.ToString("0.##", Cultura);
        var yaLaTrae = System.Text.RegularExpressions.Regex.IsMatch(nombre, $@"(?<![\d.]){System.Text.RegularExpressions.Regex.Escape(cifra)}(?![\d.]*\d)\s*%", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        return yaLaTrae ? nombre : $"{nombre} {cifra} %";
    }

    public static byte[] Generar(DatosDelPdf datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        TipografiaDelPdf.Registrar();
        var renderizador = new PdfDocumentRenderer { Document = Construir(datos) };
        renderizador.RenderDocument();
        renderizador.PdfDocument.Info.CreationDate = datos.Cotizacion.CreadaEn.UtcDateTime;
        using var salida = new MemoryStream();
        renderizador.PdfDocument.Save(salida, false);
        return salida.ToArray();
    }

    /// <summary>Todo el texto que lleva el documento, en el orden en que sale. Sirve para comprobar el contenido sin leer el PDF.</summary>
    public static IReadOnlyList<string> Textos(DatosDelPdf datos)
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
            foreach (var elemento in seccion.Elements.OfType<DocumentObject>())
            {
                Recorrer(elemento);
            }
        }

        return textos;
    }

    public static Document Construir(DatosDelPdf datos)
    {
        var c = datos.Cotizacion;
        var documento = new Document();
        documento.Info.Title = $"Cotización {c.Folio}";
        var normal = documento.Styles[StyleNames.Normal]!;
        normal.Font.Name = TipografiaDelPdf.Familia;
        normal.Font.Size = 9;
        var seccion = documento.AddSection();
        seccion.PageSetup.PageFormat = PageFormat.Letter;
        seccion.PageSetup.LeftMargin = seccion.PageSetup.RightMargin = Unit.FromCentimeter(1.8);
        seccion.PageSetup.TopMargin = seccion.PageSetup.BottomMargin = Unit.FromCentimeter(1.8);

        if (datos.Encabezado.Nombre is { Length: > 0 } negocio)
        {
            Linea(seccion, negocio, 14, true);
        }

        if (datos.Encabezado.IdentificadorFiscal is { Length: > 0 } fiscal)
        {
            Linea(seccion, fiscal, 9, false);
        }

        if (datos.Sucursal is { Length: > 0 } sucursal)
        {
            Linea(seccion, $"Sucursal: {sucursal}", 9, false);
        }

        Linea(seccion, $"Cotización {c.Folio}", 16, true).Format.SpaceBefore = Unit.FromPoint(10);
        Linea(seccion, $"Fecha: {Fecha(datos.FechaLocal)}    Vigente hasta: {Fecha(c.VigenteHasta)}", 9, false);
        Linea(seccion, $"Cliente: {c.Cliente.Nombre}", 9, false);
        if (datos.UnidadIdentificador is { Length: > 0 } identificador)
        {
            Linea(seccion, $"Unidad: {identificador}{(datos.UnidadDescripcion is { Length: > 0 } d ? " - " + d : string.Empty)}", 9, false);
        }

        // El texto guardado, tal cual y sin rótulo ni leyenda (SPEC-VEN-002 §14.3; la leyenda, pregunta V3, la redacta el negocio).
        if (c.ContextoDeBusqueda is { } contexto)
        {
            _ = Linea(seccion, contexto.Texto, 9, false);
        }

        var tabla = seccion.AddTable();
        tabla.Format.SpaceBefore = Unit.FromPoint(10);
        tabla.Borders.Width = 0.25;
        tabla.Borders.Color = Colors.Gray;
        double[] anchos = [2.4, 5.2, 1.5, 1.6, 2.2, 2.0, 2.3];
        foreach (var ancho in anchos)
        {
            _ = tabla.AddColumn(Unit.FromCentimeter(ancho));
        }

        string[] titulos = ["Código", "Descripción", "Cant.", "Unidad", "Precio", "Desc.", "Importe"];
        var cabecera = tabla.AddRow();
        cabecera.HeadingFormat = true;
        cabecera.Shading.Color = Colors.LightGray;
        for (var i = 0; i < titulos.Length; i++)
        {
            Celda(cabecera, i, titulos[i], i >= 2 && i != 3, true);
        }

        foreach (var l in c.Lineas)
        {
            var fila = tabla.AddRow();
            Celda(fila, 0, l.Codigo, false, false);
            Celda(fila, 1, l.Descripcion, false, false);
            Celda(fila, 2, l.Cantidad.ToString("0.####", Cultura), true, false);
            Celda(fila, 3, l.Unidad.Nombre, false, false);
            Celda(fila, 4, Dinero(l.PrecioLista), true, false);
            Celda(fila, 5, l.Descuento.Tipo == "ninguno" ? string.Empty : l.Descuento.Porcentaje > 0 ? $"{l.Descuento.Porcentaje.ToString("0.##", Cultura)} %" : Dinero(l.Descuento.Monto), true, false);
            Celda(fila, 6, Dinero(l.Importe), true, false);
        }

        var impuestos = c.Lineas.SelectMany(l => l.Impuestos).GroupBy(i => (i.Nombre, i.Tasa)).OrderBy(g => g.Key.Nombre, StringComparer.Ordinal).ThenBy(g => g.Key.Tasa);
        Totales(seccion, "Subtotal", c.Subtotal, c.Moneda).Format.SpaceBefore = Unit.FromPoint(8);
        if (c.DescuentoTotal > 0)
        {
            _ = Totales(seccion, "Descuento", c.DescuentoTotal, c.Moneda);
        }

        foreach (var g in impuestos)
        {
            _ = Totales(seccion, EtiquetaDeImpuesto(g.Key.Nombre, g.Key.Tasa), g.Sum(i => i.Monto), c.Moneda);
        }

        var total = Totales(seccion, "Total", c.Total, c.Moneda);
        total.Format.Font.Bold = true;
        total.Format.Font.Size = 11;
        _ = Linea(seccion, c.PreciosConImpuesto ? "Los precios incluyen impuestos." : "Los precios no incluyen impuestos.", 8, false);
        if (c.Observaciones is { Length: > 0 } observaciones)
        {
            Linea(seccion, $"Observaciones: {observaciones}", 9, false).Format.SpaceBefore = Unit.FromPoint(8);
        }

        // Leyendas, condiciones y contacto del pie: valor del negocio pendiente (duda N6); mientras no existan, el pie queda vacío. La cotización no es comprobante fiscal.
        return documento;
    }

    private static Paragraph Linea(Section seccion, string texto, double tamano, bool negrita)
    {
        var p = seccion.AddParagraph(texto);
        p.Format.Font.Size = tamano;
        p.Format.Font.Bold = negrita;
        return p;
    }

    private static Paragraph Totales(Section seccion, string etiqueta, decimal monto, string moneda)
    {
        var p = seccion.AddParagraph($"{etiqueta}: {Dinero(monto)} {moneda}");
        p.Format.Alignment = ParagraphAlignment.Right;
        return p;
    }

    private static void Celda(Row fila, int indice, string texto, bool derecha, bool negrita)
    {
        var p = fila.Cells[indice].AddParagraph(texto);
        p.Format.Font.Bold = negrita;
        p.Format.Font.Size = 8;
        if (derecha)
        {
            p.Format.Alignment = ParagraphAlignment.Right;
        }
    }

    private static string Dinero(decimal monto) => monto.ToString("N2", Cultura);

    private static string Fecha(DateOnly fecha) => fecha.ToString("dd/MM/yyyy", Cultura);
}
