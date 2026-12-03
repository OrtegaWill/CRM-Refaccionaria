using System.Text;
using Plataforma.Fiscal.Dominio.Armado;

namespace Plataforma.Fiscal.Dominio.Xml;

/// <summary>
/// Cadena original del CFDI 4.0 escrita en código (T10): el orden y los atributos de la hoja de transformación oficial <c>cadenaoriginal_4_0.xslt</c> del SAT, sin complementos. Las pruebas la
/// comparan con la hoja oficial guardada en el repositorio. Un dato opcional vacío no entra; los espacios se normalizan.
/// </summary>
public static class CadenaOriginal
{
    public static string De(Comprobante comprobante, string noCertificado)
    {
        ArgumentNullException.ThrowIfNull(comprobante);
        var e = comprobante.Encabezado;
        var d = comprobante.Decimales;
        var sb = new StringBuilder("|");
        Requerido(sb, FormatoFiscal.Version);
        Opcional(sb, e.Serie);
        Opcional(sb, e.Folio);
        Requerido(sb, FormatoFiscal.Fecha(e.Fecha));
        Opcional(sb, e.FormaPago);
        Requerido(sb, noCertificado);
        Requerido(sb, FormatoFiscal.Dinero(comprobante.SubTotal));
        Opcional(sb, comprobante.Descuento is null ? null : FormatoFiscal.Dinero(comprobante.Descuento.Value));
        Requerido(sb, FormatoFiscal.Moneda);
        Requerido(sb, FormatoFiscal.Dinero(comprobante.Total));
        Requerido(sb, e.Tipo);
        Requerido(sb, e.Exportacion);
        Opcional(sb, e.MetodoPago);
        Requerido(sb, e.LugarExpedicion);
        if (e.InformacionGlobal is { } g)
        {
            Requerido(sb, g.Periodicidad);
            Requerido(sb, g.Meses);
            Requerido(sb, g.Anio);
        }

        if (e.Relacionados is { } r)
        {
            Requerido(sb, r.TipoRelacion);
            foreach (var u in r.Uuids)
            {
                Requerido(sb, u);
            }
        }

        Requerido(sb, e.Emisor.Rfc);
        Requerido(sb, e.Emisor.Nombre);
        Requerido(sb, e.Emisor.RegimenFiscal);
        Requerido(sb, e.Receptor.Rfc);
        Requerido(sb, e.Receptor.Nombre);
        Requerido(sb, e.Receptor.DomicilioFiscal);
        Requerido(sb, e.Receptor.RegimenFiscal);
        Requerido(sb, e.Receptor.UsoCfdi);
        foreach (var c in comprobante.Conceptos)
        {
            Requerido(sb, c.ClaveProdServ);
            Opcional(sb, c.NoIdentificacion);
            Requerido(sb, FormatoFiscal.Importe(c.Cantidad, d.Cantidad));
            Requerido(sb, c.ClaveUnidad);
            Opcional(sb, c.Unidad);
            Requerido(sb, c.Descripcion);
            Requerido(sb, FormatoFiscal.Importe(c.ValorUnitario, d.ValorUnitario));
            Requerido(sb, FormatoFiscal.Importe(c.Importe, d.Importe));
            Opcional(sb, c.Descuento is null ? null : FormatoFiscal.Importe(c.Descuento.Value, d.Importe));
            Requerido(sb, c.ObjetoImp);
            foreach (var t in c.Traslados)
            {
                Requerido(sb, FormatoFiscal.Importe(t.Base, d.Importe));
                Requerido(sb, t.Impuesto);
                Requerido(sb, t.TipoFactor);
                Opcional(sb, FormatoFiscal.Tasa(t.Tasa));
                Opcional(sb, t.Importe is null ? null : FormatoFiscal.Importe(t.Importe.Value, d.Importe));
            }
        }

        foreach (var t in comprobante.Traslados)
        {
            Requerido(sb, FormatoFiscal.Dinero(t.Base));
            Requerido(sb, t.Impuesto);
            Requerido(sb, t.TipoFactor);
            Opcional(sb, FormatoFiscal.Tasa(t.Tasa));
            Opcional(sb, t.Importe is null ? null : FormatoFiscal.Dinero(t.Importe.Value));
        }

        Opcional(sb, comprobante.TotalImpuestosTrasladados is null ? null : FormatoFiscal.Dinero(comprobante.TotalImpuestosTrasladados.Value));
        return sb.Append("||").ToString();
    }

    private static void Requerido(StringBuilder sb, string valor) => sb.Append('|').Append(FormatoFiscal.Texto(valor));

    private static void Opcional(StringBuilder sb, string? valor)
    {
        if (!string.IsNullOrEmpty(valor))
        {
            Requerido(sb, valor);
        }
    }
}
