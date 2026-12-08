using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Fiscal.Dominio.Armado;

namespace Plataforma.Fiscal.Aplicacion.Proveedores;

/// <summary>
/// Convierte el comprobante armado en el cuerpo de la solicitud del proveedor que sella él (SPEC-FIS-002 §6.1 y §6.1.1, IT-424, FX4). Función pura, sin red ni reloj. Precio neto: el armado ya trae
/// <c>descuento = 0</c> e <c>importe = base</c>, así que <c>unitPrice</c> es <c>base ÷ cantidad</c> a seis decimales; <c>pricesIncludeTax</c> va siempre en falso y <c>cartDiscount</c> nunca va.
/// Solo escribe los campos publicados (R5): los demás (receptor, serie y folio, claves SAT, forma de pago) son pendiente de dato (CE-13) y no se deducen. La unidad de <c>ivaRate</c>
/// (fracción como el CFDI o porcentaje) es pendiente de dato: se escribe la fracción del armado.
/// </summary>
public static class ConvertidorDeSolicitud
{
    /// <summary>Máximo de conceptos por factura (R9).</summary>
    public const int MaximoDeConceptos = 1000;

    public const string ErrorDemasiadosConceptos = "fis.solicitud.demasiados_conceptos";
    public const string ErrorSinSoporte = "fis.solicitud.sin_soporte";

    private const string Iva = "002";
    private const string Ieps = "003";
    private const string FormatoDeFecha = "yyyy-MM-dd'T'HH:mm:ss";

    /// <summary>Los bytes de la solicitud, o el motivo por el que no se arma (nunca un valor inventado).</summary>
    public static (byte[]? Bytes, ErrorFiscal? Error) Convertir(Comprobante comprobante)
    {
        ArgumentNullException.ThrowIfNull(comprobante);
        if (comprobante.Conceptos.Count > MaximoDeConceptos)
        {
            return (null, new ErrorFiscal(ErrorDemasiadosConceptos, $"La factura tiene {comprobante.Conceptos.Count} conceptos y el proveedor admite {MaximoDeConceptos}."));
        }

        var items = new JsonArray();
        foreach (var c in comprobante.Conceptos)
        {
            if (c.Descuento is > 0m)
            {
                return (null, new ErrorFiscal(ErrorSinSoporte, "El proveedor no admite descuento por concepto: el armado debe ser a precio neto."));
            }

            var item = new JsonObject
            {
                ["quantity"] = c.Cantidad,
                ["unitPrice"] = Math.Round(c.Importe / c.Cantidad, 6, MidpointRounding.AwayFromZero),
            };
            foreach (var t in c.Traslados)
            {
                if (t.Impuesto == Iva && t.TipoFactor == "Exento")
                {
                    item["ivaExempt"] = true;
                }
                else if (t.Impuesto == Iva && t.Tasa is { } iva)
                {
                    item["ivaRate"] = iva;
                }
                else if (t.Impuesto == Ieps && t.Tasa is { } ieps)
                {
                    item["iepsRate"] = ieps;
                }
                else
                {
                    return (null, new ErrorFiscal(ErrorSinSoporte, $"El impuesto {t.Impuesto} ({t.TipoFactor}) no tiene campo conocido en la solicitud."));
                }
            }

            items.Add(item);
        }

        var cuerpo = new JsonObject
        {
            ["items"] = items,
            ["pricesIncludeTax"] = false,
            ["lineDecimals"] = 6,
            ["fecha"] = comprobante.Encabezado.Fecha.ToString(FormatoDeFecha, CultureInfo.InvariantCulture),
        };
        return (Encoding.UTF8.GetBytes(cuerpo.ToJsonString(new JsonSerializerOptions { WriteIndented = false })), null);
    }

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
