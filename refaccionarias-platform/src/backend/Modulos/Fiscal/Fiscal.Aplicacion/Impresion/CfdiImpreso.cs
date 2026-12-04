using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Plataforma.Fiscal.Aplicacion.Impresion;

/// <summary>Un concepto tal como viene en el XML timbrado. Los importes son el texto del XML: la representación impresa no vuelve a calcular nada.</summary>
public sealed record ConceptoImpreso(
    string ClaveProdServ, string? NoIdentificacion, string Cantidad, string ClaveUnidad, string? Unidad, string Descripcion, string ValorUnitario, string Importe, string? Descuento, string ObjetoImp);

/// <summary>Un impuesto del resumen del comprobante (<c>cfdi:Impuestos</c> de la raíz).</summary>
public sealed record ImpuestoImpreso(string Clase, string Impuesto, string? TipoFactor, string? TasaOCuota, string? Importe);

/// <summary>Un grupo de <c>cfdi:CfdiRelacionados</c>.</summary>
public sealed record RelacionImpresa(string TipoRelacion, IReadOnlyList<string> Uuids);

/// <summary><c>cfdi:InformacionGlobal</c> de la factura global.</summary>
public sealed record InformacionGlobalImpresa(string Periodicidad, string Meses, string Anio);

/// <summary>El timbre fiscal digital 1.1 (<c>tfd:TimbreFiscalDigital</c>).</summary>
public sealed record TimbreImpreso(string Version, string Uuid, string FechaTimbrado, string RfcProvCertif, string? Leyenda, string SelloCfd, string NoCertificadoSat, string SelloSat)
{
    /// <summary>
    /// Cadena original del complemento de certificación digital del SAT (S8, regla 2.7.1.7): <c>||Version|UUID|FechaTimbrado|RfcProvCertif|Leyenda|SelloCFD|NoCertificadoSAT||</c>, con
    /// <c>Leyenda</c> solo si existe y cada valor con los espacios normalizados, como la hoja del SAT.
    /// </summary>
    public string CadenaOriginal
    {
        get
        {
            var partes = new List<string> { Version, Uuid, FechaTimbrado, RfcProvCertif };
            if (Leyenda is { } leyenda)
            {
                partes.Add(leyenda);
            }

            partes.Add(SelloCfd);
            partes.Add(NoCertificadoSat);
            return "||" + string.Join('|', partes.Select(CfdiImpreso.Normalizar)) + "||";
        }
    }
}

/// <summary>
/// Lo que se imprime de un CFDI 4.0 timbrado (SPEC-FIS-001 §6.1 punto 16). Se lee **del XML timbrado**, nunca de las tablas: la representación impresa dice lo mismo que el documento fiscal.
/// </summary>
public sealed record CfdiImpreso(
    string TipoDeComprobante,
    string? Serie,
    string? Folio,
    string Fecha,
    string LugarExpedicion,
    string? FormaPago,
    string? MetodoPago,
    string Moneda,
    string? TipoCambio,
    string Exportacion,
    string NoCertificado,
    string Sello,
    string SubTotal,
    string? Descuento,
    string Total,
    string EmisorRfc,
    string EmisorNombre,
    string EmisorRegimen,
    string ReceptorRfc,
    string ReceptorNombre,
    string ReceptorDomicilio,
    string ReceptorRegimen,
    string UsoCfdi,
    InformacionGlobalImpresa? InformacionGlobal,
    IReadOnlyList<RelacionImpresa> Relaciones,
    IReadOnlyList<ConceptoImpreso> Conceptos,
    IReadOnlyList<ImpuestoImpreso> Impuestos,
    string? TotalTrasladados,
    string? TotalRetenidos,
    TimbreImpreso Timbre)
{
    public const string EspacioCfdi = "http://www.sat.gob.mx/cfd/4";
    public const string EspacioTimbre = "http://www.sat.gob.mx/TimbreFiscalDigital";

    /// <summary>Lee el XML timbrado. Sin DTD ni recursos externos. Si no es un CFDI 4.0 con timbre, lanza: el XML guardado ya se verificó al timbrar.</summary>
    public static CfdiImpreso Leer(byte[] xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        XDocument doc;
        using (var flujo = new MemoryStream(xml, writable: false))
        using (var lector = XmlReader.Create(flujo, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
        {
            doc = XDocument.Load(lector);
        }

        XNamespace cfdi = EspacioCfdi;
        XNamespace tfd = EspacioTimbre;
        var raiz = doc.Root is { } r && r.Name == cfdi + "Comprobante" ? r : throw new InvalidOperationException("El XML no es un cfdi:Comprobante 4.0.");
        var emisor = Hijo(raiz, cfdi + "Emisor");
        var receptor = Hijo(raiz, cfdi + "Receptor");
        var timbre = raiz.Element(cfdi + "Complemento")?.Element(tfd + "TimbreFiscalDigital") ?? throw new InvalidOperationException("El XML no trae el timbre fiscal digital.");
        var global = raiz.Element(cfdi + "InformacionGlobal");
        var resumen = raiz.Element(cfdi + "Impuestos");
        var impuestos = new List<ImpuestoImpreso>();
        if (resumen is not null)
        {
            foreach (var (grupo, clase) in new[] { ("Traslados", "Traslado"), ("Retenciones", "Retencion") })
            {
                impuestos.AddRange(resumen.Element(cfdi + grupo)?.Elements(cfdi + clase).Select(i => new ImpuestoImpreso(
                    clase, Requerido(i, "Impuesto"), Opcional(i, "TipoFactor"), Opcional(i, "TasaOCuota"), Opcional(i, "Importe"))) ?? []);
            }
        }

        return new CfdiImpreso(
            Requerido(raiz, "TipoDeComprobante"),
            Opcional(raiz, "Serie"),
            Opcional(raiz, "Folio"),
            Requerido(raiz, "Fecha"),
            Requerido(raiz, "LugarExpedicion"),
            Opcional(raiz, "FormaPago"),
            Opcional(raiz, "MetodoPago"),
            Requerido(raiz, "Moneda"),
            Opcional(raiz, "TipoCambio"),
            Requerido(raiz, "Exportacion"),
            Requerido(raiz, "NoCertificado"),
            Requerido(raiz, "Sello"),
            Requerido(raiz, "SubTotal"),
            Opcional(raiz, "Descuento"),
            Requerido(raiz, "Total"),
            Requerido(emisor, "Rfc"),
            Requerido(emisor, "Nombre"),
            Requerido(emisor, "RegimenFiscal"),
            Requerido(receptor, "Rfc"),
            Requerido(receptor, "Nombre"),
            Requerido(receptor, "DomicilioFiscalReceptor"),
            Requerido(receptor, "RegimenFiscalReceptor"),
            Requerido(receptor, "UsoCFDI"),
            global is null ? null : new InformacionGlobalImpresa(Requerido(global, "Periodicidad"), Requerido(global, "Meses"), Requerido(global, "Año")),
            [.. raiz.Elements(cfdi + "CfdiRelacionados").Select(g => new RelacionImpresa(
                Requerido(g, "TipoRelacion"), [.. g.Elements(cfdi + "CfdiRelacionado").Select(x => Requerido(x, "UUID"))]))],
            [.. (raiz.Element(cfdi + "Conceptos")?.Elements(cfdi + "Concepto") ?? []).Select(c => new ConceptoImpreso(
                Requerido(c, "ClaveProdServ"), Opcional(c, "NoIdentificacion"), Requerido(c, "Cantidad"), Requerido(c, "ClaveUnidad"), Opcional(c, "Unidad"), Requerido(c, "Descripcion"),
                Requerido(c, "ValorUnitario"), Requerido(c, "Importe"), Opcional(c, "Descuento"), Requerido(c, "ObjetoImp")))],
            impuestos,
            resumen is null ? null : Opcional(resumen, "TotalImpuestosTrasladados"),
            resumen is null ? null : Opcional(resumen, "TotalImpuestosRetenidos"),
            new TimbreImpreso(
                Requerido(timbre, "Version"), Requerido(timbre, "UUID"), Requerido(timbre, "FechaTimbrado"), Requerido(timbre, "RfcProvCertif"), Opcional(timbre, "Leyenda"),
                Requerido(timbre, "SelloCFD"), Requerido(timbre, "NoCertificadoSAT"), Requerido(timbre, "SelloSAT")));
    }

    /// <summary>Como <c>normalize-space</c> de XPath: sin espacios al inicio ni al final, y cada racha de espacios, tabuladores o saltos, un solo espacio.</summary>
    internal static string Normalizar(string valor)
    {
        var sb = new StringBuilder(valor.Length);
        var espacio = false;
        foreach (var ch in valor)
        {
            if (ch is ' ' or '\t' or '\r' or '\n')
            {
                espacio = sb.Length > 0;
                continue;
            }

            if (espacio)
            {
                sb.Append(' ');
                espacio = false;
            }

            sb.Append(ch);
        }

        return sb.ToString();
    }

    private static XElement Hijo(XElement padre, XName nombre) => padre.Element(nombre) ?? throw new InvalidOperationException($"El XML no trae {nombre.LocalName}.");

    private static string Requerido(XElement e, string atributo) =>
        e.Attribute(atributo)?.Value ?? throw new InvalidOperationException($"El XML no trae {e.Name.LocalName}/@{atributo}.");

    private static string? Opcional(XElement e, string atributo) => e.Attribute(atributo)?.Value;
}
