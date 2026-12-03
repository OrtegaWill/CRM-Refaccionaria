using System.Text;
using System.Xml;
using Plataforma.Fiscal.Dominio.Armado;

namespace Plataforma.Fiscal.Dominio.Xml;

/// <summary>Escribe el CFDI 4.0 (S2, <c>cfdv40.xsd</c>) con los decimales del punto 10: seis en conceptos de una individual o egreso, dos en los de la global. Solo UTF-8, sin complementos.</summary>
public static class ConstructorDeXml
{
    public const string EspacioCfdi = "http://www.sat.gob.mx/cfd/4";
    public const string EspacioXsi = "http://www.w3.org/2001/XMLSchema-instance";
    public const string UbicacionDelEsquema = "http://www.sat.gob.mx/cfd/4 http://www.sat.gob.mx/sitio_internet/cfd/4/cfdv40.xsd";

    // certificadoBase64: el certificado público en DER y base64. Vacío solo si sella el PAC.
    // sello: en base64; null mientras se arma lo que se va a sellar.
    public static string Construir(Comprobante comprobante, string noCertificado, string certificadoBase64, string? sello)
    {
        ArgumentNullException.ThrowIfNull(comprobante);
        var e = comprobante.Encabezado;
        var d = comprobante.Decimales;
        using var memoria = new MemoryStream();
        var ajustes = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false, OmitXmlDeclaration = false };
        using (var w = XmlWriter.Create(memoria, ajustes))
        {
            w.WriteStartDocument();
            w.WriteStartElement("cfdi", "Comprobante", EspacioCfdi);
            w.WriteAttributeString("xmlns", "xsi", null, EspacioXsi);
            w.WriteAttributeString("schemaLocation", EspacioXsi, UbicacionDelEsquema);
            w.WriteAttributeString("Version", FormatoFiscal.Version);
            Atributo(w, "Serie", e.Serie);
            Atributo(w, "Folio", e.Folio);
            w.WriteAttributeString("Fecha", FormatoFiscal.Fecha(e.Fecha));
            if (sello is not null)
            {
                w.WriteAttributeString("Sello", sello);
            }

            Atributo(w, "FormaPago", e.FormaPago);
            w.WriteAttributeString("NoCertificado", noCertificado);
            if (certificadoBase64.Length > 0)
            {
                w.WriteAttributeString("Certificado", certificadoBase64);
            }

            w.WriteAttributeString("SubTotal", FormatoFiscal.Dinero(comprobante.SubTotal));
            if (comprobante.Descuento is not null)
            {
                w.WriteAttributeString("Descuento", FormatoFiscal.Dinero(comprobante.Descuento.Value));
            }

            w.WriteAttributeString("Moneda", FormatoFiscal.Moneda);
            w.WriteAttributeString("Total", FormatoFiscal.Dinero(comprobante.Total));
            w.WriteAttributeString("TipoDeComprobante", e.Tipo);
            w.WriteAttributeString("Exportacion", e.Exportacion);
            Atributo(w, "MetodoPago", e.MetodoPago);
            w.WriteAttributeString("LugarExpedicion", e.LugarExpedicion);

            if (e.InformacionGlobal is { } g)
            {
                w.WriteStartElement("cfdi", "InformacionGlobal", EspacioCfdi);
                w.WriteAttributeString("Periodicidad", g.Periodicidad);
                w.WriteAttributeString("Meses", g.Meses);
                w.WriteAttributeString("Año", g.Anio);
                w.WriteEndElement();
            }

            if (e.Relacionados is { } r)
            {
                w.WriteStartElement("cfdi", "CfdiRelacionados", EspacioCfdi);
                w.WriteAttributeString("TipoRelacion", r.TipoRelacion);
                foreach (var u in r.Uuids)
                {
                    w.WriteStartElement("cfdi", "CfdiRelacionado", EspacioCfdi);
                    w.WriteAttributeString("UUID", u);
                    w.WriteEndElement();
                }

                w.WriteEndElement();
            }

            w.WriteStartElement("cfdi", "Emisor", EspacioCfdi);
            w.WriteAttributeString("Rfc", e.Emisor.Rfc);
            w.WriteAttributeString("Nombre", FormatoFiscal.Texto(e.Emisor.Nombre));
            w.WriteAttributeString("RegimenFiscal", e.Emisor.RegimenFiscal);
            w.WriteEndElement();

            w.WriteStartElement("cfdi", "Receptor", EspacioCfdi);
            w.WriteAttributeString("Rfc", e.Receptor.Rfc);
            w.WriteAttributeString("Nombre", FormatoFiscal.Texto(e.Receptor.Nombre));
            w.WriteAttributeString("DomicilioFiscalReceptor", e.Receptor.DomicilioFiscal);
            w.WriteAttributeString("RegimenFiscalReceptor", e.Receptor.RegimenFiscal);
            w.WriteAttributeString("UsoCFDI", e.Receptor.UsoCfdi);
            w.WriteEndElement();

            w.WriteStartElement("cfdi", "Conceptos", EspacioCfdi);
            foreach (var c in comprobante.Conceptos)
            {
                w.WriteStartElement("cfdi", "Concepto", EspacioCfdi);
                w.WriteAttributeString("ClaveProdServ", c.ClaveProdServ);
                Atributo(w, "NoIdentificacion", c.NoIdentificacion is null ? null : FormatoFiscal.Texto(c.NoIdentificacion));
                w.WriteAttributeString("Cantidad", FormatoFiscal.Importe(c.Cantidad, d.Cantidad));
                w.WriteAttributeString("ClaveUnidad", c.ClaveUnidad);
                Atributo(w, "Unidad", c.Unidad is null ? null : FormatoFiscal.Texto(c.Unidad));
                w.WriteAttributeString("Descripcion", FormatoFiscal.Texto(c.Descripcion));
                w.WriteAttributeString("ValorUnitario", FormatoFiscal.Importe(c.ValorUnitario, d.ValorUnitario));
                w.WriteAttributeString("Importe", FormatoFiscal.Importe(c.Importe, d.Importe));
                if (c.Descuento is not null)
                {
                    w.WriteAttributeString("Descuento", FormatoFiscal.Importe(c.Descuento.Value, d.Importe));
                }

                w.WriteAttributeString("ObjetoImp", c.ObjetoImp);
                if (c.Traslados.Count > 0)
                {
                    w.WriteStartElement("cfdi", "Impuestos", EspacioCfdi);
                    w.WriteStartElement("cfdi", "Traslados", EspacioCfdi);
                    foreach (var t in c.Traslados)
                    {
                        w.WriteStartElement("cfdi", "Traslado", EspacioCfdi);
                        w.WriteAttributeString("Base", FormatoFiscal.Importe(t.Base, d.Importe));
                        w.WriteAttributeString("Impuesto", t.Impuesto);
                        w.WriteAttributeString("TipoFactor", t.TipoFactor);
                        Atributo(w, "TasaOCuota", FormatoFiscal.Tasa(t.Tasa));
                        Atributo(w, "Importe", t.Importe is null ? null : FormatoFiscal.Importe(t.Importe.Value, d.Importe));
                        w.WriteEndElement();
                    }

                    w.WriteEndElement();
                    w.WriteEndElement();
                }

                w.WriteEndElement();
            }

            w.WriteEndElement();

            if (comprobante.Traslados.Count > 0)
            {
                w.WriteStartElement("cfdi", "Impuestos", EspacioCfdi);
                if (comprobante.TotalImpuestosTrasladados is not null)
                {
                    w.WriteAttributeString("TotalImpuestosTrasladados", FormatoFiscal.Dinero(comprobante.TotalImpuestosTrasladados.Value));
                }

                w.WriteStartElement("cfdi", "Traslados", EspacioCfdi);
                foreach (var t in comprobante.Traslados)
                {
                    w.WriteStartElement("cfdi", "Traslado", EspacioCfdi);
                    w.WriteAttributeString("Base", FormatoFiscal.Dinero(t.Base));
                    w.WriteAttributeString("Impuesto", t.Impuesto);
                    w.WriteAttributeString("TipoFactor", t.TipoFactor);
                    Atributo(w, "TasaOCuota", FormatoFiscal.Tasa(t.Tasa));
                    Atributo(w, "Importe", t.Importe is null ? null : FormatoFiscal.Dinero(t.Importe.Value));
                    w.WriteEndElement();
                }

                w.WriteEndElement();
                w.WriteEndElement();
            }

            w.WriteEndElement();
            w.WriteEndDocument();
        }

        return Encoding.UTF8.GetString(memoria.ToArray());
    }

    private static void Atributo(XmlWriter w, string nombre, string? valor)
    {
        if (!string.IsNullOrEmpty(valor))
        {
            w.WriteAttributeString(nombre, valor);
        }
    }
}
