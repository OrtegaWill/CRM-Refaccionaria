using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Fiscal.Dominio.Armado;

namespace Plataforma.Fiscal.Aplicacion.Proveedores;

/// <summary>
/// Convierte el comprobante armado en el cuerpo de la solicitud del proveedor que sella él (SPEC-FIS-002 §6.1 y §6.1.1; IT-424, FX4; IT-592). Función pura, sin red ni reloj. Precio neto: el
/// armado ya trae <c>descuento = 0</c> e <c>importe = base</c>, así que <c>unitPrice</c> es <c>base ÷ cantidad</c> a seis decimales; <c>pricesIncludeTax</c> va siempre en falso y
/// <c>cartDiscount</c> nunca va. Los nombres de campo son los del esquema publicado del proveedor (<c>InvoiceCreate</c> y <c>CreditNoteCreate</c>, IT-592): emisor por <c>merchantId</c>,
/// receptor, serie y folio, forma, método y uso, claves SAT por concepto, <c>informacionGlobal</c> en la global y <c>cfdiRelacionados</c> en la sustitución. El egreso (tipo «E») es una nota
/// de crédito: <c>relatedUuid</c> y <c>tipoRelacion</c> en lugar de <c>cfdiRelacionados</c>, sin <c>metodoPago</c> ni <c>informacionGlobal</c>. Un dato faltante no se deduce: error con código.
/// </summary>
public static class ConvertidorDeSolicitud
{
    /// <summary>Máximo de conceptos por factura (R9).</summary>
    public const int MaximoDeConceptos = 1000;

    public const string ErrorDemasiadosConceptos = "fis.solicitud.demasiados_conceptos";
    public const string ErrorSinSoporte = "fis.solicitud.sin_soporte";
    public const string ErrorFaltaDato = "fis.solicitud.falta_dato";

    /// <summary>Propiedad que distingue el cuerpo de una nota de crédito (<c>POST /v1/credit_notes</c>) del de una factura.</summary>
    public const string CampoDeNotaDeCredito = "relatedUuid";

    private const string Iva = "002";
    private const string Ieps = "003";
    private const string Egreso = "E";
    private const string FormatoDeFecha = "yyyy-MM-dd'T'HH:mm:ss";

    /// <summary>Los bytes de la solicitud, o el motivo por el que no se arma (nunca un valor inventado). <paramref name="emisorEnProveedor"/> es el <c>merchantId</c> del emisor.</summary>
    public static (byte[]? Bytes, ErrorFiscal? Error) Convertir(Comprobante comprobante, string? emisorEnProveedor)
    {
        ArgumentNullException.ThrowIfNull(comprobante);
        if (comprobante.Conceptos.Count > MaximoDeConceptos)
        {
            return (null, new ErrorFiscal(ErrorDemasiadosConceptos, $"La factura tiene {comprobante.Conceptos.Count} conceptos y el proveedor admite {MaximoDeConceptos}."));
        }

        var e = comprobante.Encabezado;
        var esNota = string.Equals(e.Tipo, Egreso, StringComparison.Ordinal);
        var r = e.Receptor;
        var falta = Falta(("emisorEnProveedor", emisorEnProveedor), ("formaPago", e.FormaPago), ("usoCfdi", r?.UsoCfdi), ("serie", e.Serie), ("folio", e.Folio))
            ?? Falta(("receptor.rfc", r?.Rfc), ("receptor.nombre", r?.Nombre), ("receptor.codigoPostal", r?.DomicilioFiscal), ("receptor.regimenFiscal", r?.RegimenFiscal))
            ?? (esNota ? null : Falta(("metodoPago", e.MetodoPago)));
        if (falta is not null)
        {
            return (null, falta);
        }

        var items = new JsonArray();
        foreach (var c in comprobante.Conceptos)
        {
            var (item, error) = Concepto(c);
            if (error is not null)
            {
                return (null, error);
            }

            items.Add(item);
        }

        var cuerpo = new JsonObject
        {
            ["merchantId"] = emisorEnProveedor,
            ["fecha"] = e.Fecha.ToString(FormatoDeFecha, CultureInfo.InvariantCulture),
            ["serie"] = e.Serie,
            ["folio"] = e.Folio,
            ["formaPago"] = e.FormaPago,
            ["usoCfdi"] = r!.UsoCfdi,
            ["receiver"] = new JsonObject { ["rfc"] = r.Rfc, ["name"] = r.Nombre, ["zip"] = r.DomicilioFiscal, ["regimenFiscal"] = r.RegimenFiscal },
            ["items"] = items,
            ["pricesIncludeTax"] = false,
            ["lineDecimals"] = 6,
        };

        if (esNota)
        {
            if (e.Relacionados is not { Uuids.Count: 1 } relacion || string.IsNullOrWhiteSpace(relacion.Uuids[0]))
            {
                return (null, new ErrorFiscal(ErrorSinSoporte, "La nota de crédito del proveedor se relaciona con un solo comprobante."));
            }

            cuerpo[CampoDeNotaDeCredito] = relacion.Uuids[0];
            cuerpo["tipoRelacion"] = relacion.TipoRelacion;
        }
        else
        {
            cuerpo["metodoPago"] = e.MetodoPago;
            if (e.Relacionados is { } relacion)
            {
                cuerpo["cfdiRelacionados"] = new JsonObject { ["tipoRelacion"] = relacion.TipoRelacion, ["uuids"] = new JsonArray([.. relacion.Uuids.Select(u => (JsonNode?)u)]) };
            }

            if (e.InformacionGlobal is { } global)
            {
                if (!int.TryParse(global.Anio, NumberStyles.None, CultureInfo.InvariantCulture, out var anio))
                {
                    return (null, new ErrorFiscal(ErrorFaltaDato, "Falta el año de la información global."));
                }

                cuerpo["informacionGlobal"] = new JsonObject { ["periodicidad"] = global.Periodicidad, ["meses"] = global.Meses, ["anio"] = anio };
            }
        }

        return (Encoding.UTF8.GetBytes(cuerpo.ToJsonString(new JsonSerializerOptions { WriteIndented = false })), null);
    }

    /// <summary>Si el cuerpo guardado es de nota de crédito (va a <c>/v1/credit_notes</c>).</summary>
    public static bool EsNotaDeCredito(ReadOnlySpan<byte> cuerpo)
    {
        try
        {
            return JsonNode.Parse(cuerpo) is JsonObject json && json.ContainsKey(CampoDeNotaDeCredito);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static (JsonObject? Item, ErrorFiscal? Error) Concepto(ConceptoFiscal c)
    {
        if (c.Descuento is > 0m)
        {
            return (null, new ErrorFiscal(ErrorSinSoporte, "El proveedor no admite descuento por concepto: el armado debe ser a precio neto."));
        }

        if (Falta(("claveProdServ", c.ClaveProdServ), ("claveUnidad", c.ClaveUnidad), ("descripcion", c.Descripcion)) is { } falta)
        {
            return (null, falta);
        }

        var item = new JsonObject
        {
            ["productCode"] = c.ClaveProdServ,
            ["unitCode"] = c.ClaveUnidad,
            ["description"] = c.Descripcion,
            ["quantity"] = c.Cantidad,
            ["unitPrice"] = Math.Round(c.Importe / c.Cantidad, 6, MidpointRounding.AwayFromZero),
        };
        if (!string.IsNullOrWhiteSpace(c.Unidad))
        {
            item["unit"] = c.Unidad;
        }

        if (!string.IsNullOrWhiteSpace(c.NoIdentificacion))
        {
            item["noIdentificacion"] = c.NoIdentificacion;
        }

        foreach (var t in c.Traslados)
        {
            var campo = t switch
            {
                { Impuesto: Iva, TipoFactor: "Exento" } => "ivaExempt",
                { Impuesto: Iva, Tasa: not null } => "ivaRate",
                { Impuesto: Ieps, Tasa: not null } => "iepsRate",
                _ => null,
            };
            if (campo is null)
            {
                return (null, new ErrorFiscal(ErrorSinSoporte, $"El impuesto {t.Impuesto} ({t.TipoFactor}) no tiene campo conocido en la solicitud."));
            }

            // Una sola tasa por impuesto y concepto: un concepto con varias tasas (CE-15) no cabe y no se parte por cuenta propia.
            if (item.ContainsKey(campo) || (campo == "ivaExempt" && item.ContainsKey("ivaRate")) || (campo == "ivaRate" && item.ContainsKey("ivaExempt")))
            {
                return (null, new ErrorFiscal(ErrorSinSoporte, "El concepto lleva varias tasas del mismo impuesto y el proveedor admite una (CE-15)."));
            }

            item[campo] = campo == "ivaExempt" ? JsonValue.Create(true) : JsonValue.Create(t.Tasa!.Value);
        }

        return (item, null);
    }

    private static ErrorFiscal? Falta(params (string Campo, string? Valor)[] campos) =>
        campos.FirstOrDefault(x => string.IsNullOrWhiteSpace(x.Valor)) is { Campo: { } campo }
            ? new ErrorFiscal(ErrorFaltaDato, $"Falta {campo} para la solicitud al proveedor.")
            : null;

    /// <summary>El mismo cuerpo con otra fecha (volver a armar): nada más cambia.</summary>
    public static byte[] ConFecha(ReadOnlySpan<byte> cuerpo, DateTime fecha)
    {
        var json = JsonNode.Parse(cuerpo) as JsonObject ?? throw new FormatException("La solicitud guardada no es un objeto JSON.");
        json["fecha"] = fecha.ToString(FormatoDeFecha, CultureInfo.InvariantCulture);
        return Encoding.UTF8.GetBytes(json.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
    }

    /// <summary>DEC-245 (B5): el total del proveedor coincide con el armado si la diferencia no pasa de la tolerancia, en centavos.</summary>
    public static bool TotalDentroDeTolerancia(decimal totalDelProveedor, decimal totalArmado, int toleranciaEnCentavos)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(toleranciaEnCentavos);
        return Math.Abs(totalDelProveedor - totalArmado) <= toleranciaEnCentavos / 100m;
    }
}
