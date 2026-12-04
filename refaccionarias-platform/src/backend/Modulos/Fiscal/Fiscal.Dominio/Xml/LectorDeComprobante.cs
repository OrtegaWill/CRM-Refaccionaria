using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Plataforma.Fiscal.Dominio.Armado;

namespace Plataforma.Fiscal.Dominio.Xml;

/// <summary>
/// Lee de vuelta un XML escrito por <see cref="ConstructorDeXml"/> (SPEC-FIS-001 §6.1 punto 8, paso 3 de «Resolver porConfirmar»): para volver a armar con fecha nueva se parte de los bytes
/// ya sellados y no de la venta, así que todo lo demás queda igual. Volver a escribir lo leído con el mismo certificado y sello da los mismos bytes (lo comprueban las pruebas).
/// No lee complementos ni el ajuste interno de cada línea: no se escriben.
/// </summary>
public static class LectorDeComprobante
{
    private static readonly XNamespace Cfdi = ConstructorDeXml.EspacioCfdi;

    public static Comprobante Leer(ReadOnlySpan<byte> xml)
    {
        var ajustes = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var flujo = new MemoryStream(xml.ToArray());
        using var lector = XmlReader.Create(flujo, ajustes);
        var raiz = XDocument.Load(lector).Root ?? throw new FormatException("El XML no tiene raíz.");
        if (raiz.Name != Cfdi + "Comprobante")
        {
            throw new FormatException("El XML no es un comprobante CFDI 4.0.");
        }

        var global = raiz.Element(Cfdi + "InformacionGlobal") is { } g
            ? new InformacionGlobal(Requerido(g, "Periodicidad"), Requerido(g, "Meses"), Requerido(g, "Año"))
            : null;
        var relacionados = raiz.Element(Cfdi + "CfdiRelacionados") is { } r
            ? new Relacionados(Requerido(r, "TipoRelacion"), [.. r.Elements(Cfdi + "CfdiRelacionado").Select(u => Requerido(u, "UUID"))])
            : null;
        var emisor = raiz.Element(Cfdi + "Emisor") ?? throw new FormatException("Falta el emisor.");
        var receptor = raiz.Element(Cfdi + "Receptor") ?? throw new FormatException("Falta el receptor.");
        var encabezado = new EncabezadoDeComprobante(
            Requerido(raiz, "TipoDeComprobante"),
            Opcional(raiz, "Serie"),
            Opcional(raiz, "Folio"),
            DateTime.ParseExact(Requerido(raiz, "Fecha"), "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None),
            Opcional(raiz, "FormaPago"),
            Opcional(raiz, "MetodoPago"),
            Requerido(raiz, "LugarExpedicion"),
            Requerido(raiz, "Exportacion"),
            new Emisor(Requerido(emisor, "Rfc"), Requerido(emisor, "Nombre"), Requerido(emisor, "RegimenFiscal")),
            new Receptor(Requerido(receptor, "Rfc"), Requerido(receptor, "Nombre"), Requerido(receptor, "DomicilioFiscalReceptor"), Requerido(receptor, "RegimenFiscalReceptor"), Requerido(receptor, "UsoCFDI")),
            relacionados,
            global);

        var conceptos = (raiz.Element(Cfdi + "Conceptos")?.Elements(Cfdi + "Concepto") ?? []).Select(c => new ConceptoFiscal(
            Requerido(c, "ClaveProdServ"),
            Opcional(c, "NoIdentificacion"),
            Numero(c, "Cantidad"),
            Requerido(c, "ClaveUnidad"),
            Opcional(c, "Unidad"),
            Requerido(c, "Descripcion"),
            Numero(c, "ValorUnitario"),
            Numero(c, "Importe"),
            NumeroOpcional(c, "Descuento"),
            Requerido(c, "ObjetoImp"),
            [.. Traslados(c).Select(t => new TrasladoDeConcepto(Requerido(t, "Impuesto"), Requerido(t, "TipoFactor"), NumeroOpcional(t, "TasaOCuota"), Numero(t, "Base"), NumeroOpcional(t, "Importe")))]))
            .ToList();

        var resumen = raiz.Element(Cfdi + "Impuestos");
        var grupos = Traslados(raiz).Select(t => new GrupoDeTraslado(Requerido(t, "Impuesto"), Requerido(t, "TipoFactor"), NumeroOpcional(t, "TasaOCuota"), Numero(t, "Base"), NumeroOpcional(t, "Importe"))).ToList();
        return new Comprobante(
            encabezado,
            conceptos,
            Numero(raiz, "SubTotal"),
            NumeroOpcional(raiz, "Descuento"),
            grupos,
            resumen is null ? null : NumeroOpcional(resumen, "TotalImpuestosTrasladados"),
            Numero(raiz, "Total"));
    }

    private static IEnumerable<XElement> Traslados(XElement padre) =>
        padre.Element(Cfdi + "Impuestos")?.Element(Cfdi + "Traslados")?.Elements(Cfdi + "Traslado") ?? [];

    private static string Requerido(XElement e, string atributo) =>
        (string?)e.Attribute(atributo) ?? throw new FormatException($"Falta el atributo {atributo} en {e.Name.LocalName}.");

    private static string? Opcional(XElement e, string atributo) => (string?)e.Attribute(atributo);

    private static decimal Numero(XElement e, string atributo) => decimal.Parse(Requerido(e, atributo), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

    private static decimal? NumeroOpcional(XElement e, string atributo) => Opcional(e, atributo) is { } v ? decimal.Parse(v, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture) : null;
}
