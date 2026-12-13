using System.Xml;

namespace Plataforma.Fiscal.Aplicacion.Cola;

/// <summary>
/// Esperas de reintento de la cola (SPEC-FIS-001 §6.1 punto 8): tras <c>NoEnviado</c> o <c>NoDisponible</c>, 30 s, 1, 2, 5, 15 y 30 minutos, y después cada 30, con ±20 % al azar. Sin límite de
/// intentos: estar sin internet no es un error del comprobante.
/// </summary>
public static class EsperasDeLaCola
{
    private static readonly TimeSpan[] Tabla =
        [TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30)];

    /// <param name="fallos">Fallos seguidos, contando el de ahora (1 = primero).</param>
    /// <param name="azar">Entre -1 y 1: se escala a ±20 %.</param>
    public static TimeSpan Siguiente(int fallos, double azar)
    {
        var baseDeEspera = Tabla[Math.Clamp(fallos, 1, Tabla.Length) - 1];
        return TimeSpan.FromMilliseconds(baseDeEspera.TotalMilliseconds * (1 + (0.2 * Math.Clamp(azar, -1, 1))));
    }

    /// <summary>Lo mismo, sin adelantarse al <c>Retry-After</c> del proveedor (SPEC-FIS-002 §6.3 y §6.9; mutación 12).</summary>
    public static TimeSpan Siguiente(int fallos, double azar, TimeSpan? reintentarDespues)
    {
        var espera = Siguiente(fallos, azar);
        return reintentarDespues is { } minimo && minimo > espera ? minimo : espera;
    }
}

/// <summary>Lo que se sacó del XML recibido del proveedor.</summary>
public sealed record TimbreLeido(string Uuid, string? CertificadoSat, DateTime? FechaTimbrado);

/// <summary>
/// Verificación de lo recibido antes de guardarlo como timbrado (punto 8; mutación 6): XML sin DTD ni entidades externas, un solo <c>tfd:TimbreFiscalDigital</c> con folio fiscal válido, y su
/// <c>SelloCFD</c> igual a <b>nuestro</b> sello, que además es el del comprobante recibido. Si sella el proveedor (sello nulo) no hay sello nuestro: la cola compara entonces serie, folio, RFC del receptor y total con
/// <see cref="Coincide"/> (IT-592), también en la resolución manual, donde el adaptador no coteja.
/// </summary>
public static class VerificacionDeTimbrado
{
    public const string EspacioTimbre = "http://www.sat.gob.mx/TimbreFiscalDigital";
    public const string EspacioCfdi = "http://www.sat.gob.mx/cfd/4";

    public static TimbreLeido? Verificar(ReadOnlySpan<byte> recibido, string? nuestroSello, out string motivo)
    {
        motivo = string.Empty;
        XmlDocument documento;
        try
        {
            documento = new XmlDocument { XmlResolver = null };
            using var flujo = new MemoryStream(recibido.ToArray());
            using var lector = XmlReader.Create(flujo, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            documento.Load(lector);
        }
        catch (XmlException)
        {
            motivo = "El XML recibido no es XML válido o trae DTD.";
            return null;
        }

        var raiz = documento.DocumentElement;
        if (raiz is null || raiz.LocalName != "Comprobante" || raiz.NamespaceURI != EspacioCfdi)
        {
            motivo = "El XML recibido no es un comprobante.";
            return null;
        }

        var timbres = documento.GetElementsByTagName("TimbreFiscalDigital", EspacioTimbre);
        if (timbres.Count != 1 || timbres[0] is not XmlElement timbre)
        {
            motivo = "El XML recibido no trae exactamente un timbre.";
            return null;
        }

        if (nuestroSello is not null && (!string.Equals(raiz.GetAttribute("Sello"), nuestroSello, StringComparison.Ordinal) || !string.Equals(timbre.GetAttribute("SelloCFD"), nuestroSello, StringComparison.Ordinal)))
        {
            motivo = "El sello del XML recibido no es el nuestro.";
            return null;
        }

        var uuid = timbre.GetAttribute("UUID");
        if (uuid.Length != 36 || !Guid.TryParseExact(uuid, "D", out _))
        {
            motivo = "El folio fiscal del timbre no es válido.";
            return null;
        }

        var certificado = timbre.GetAttribute("NoCertificadoSAT");
        DateTime? fecha = DateTime.TryParse(timbre.GetAttribute("FechaTimbrado"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var f) ? f : null;
        return new TimbreLeido(uuid, certificado.Length == 20 ? certificado : null, fecha);
    }

    /// <summary>
    /// Cuando sella el proveedor (IT-592, revisión fiscal): serie, folio, RFC del receptor del XML iguales a lo guardado del comprobante, y total dentro de la tolerancia (DEC-245). Sin esto, la resolución manual con el folio
    /// fiscal de otra factura la ligaría a este comprobante.
    /// </summary>
    public static bool Coincide(ReadOnlySpan<byte> recibido, ComprobanteBuscado esperado, out string motivo)
    {
        ArgumentNullException.ThrowIfNull(esperado);
        motivo = MotivoOtroComprobante;
        var documento = new XmlDocument { XmlResolver = null };
        try
        {
            using var flujo = new MemoryStream(recibido.ToArray());
            using var lector = XmlReader.Create(flujo, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            documento.Load(lector);
        }
        catch (XmlException)
        {
            return false;
        }

        var raiz = documento.DocumentElement;
        if (raiz is null)
        {
            return false;
        }

        var receptores = raiz.GetElementsByTagName("Receptor", EspacioCfdi);
        var coincide = string.Equals(raiz.GetAttribute("Serie"), esperado.Serie, StringComparison.Ordinal)
            && string.Equals(raiz.GetAttribute("Folio"), esperado.Folio, StringComparison.Ordinal)
            && receptores.Count == 1 && receptores[0] is XmlElement receptor && string.Equals(receptor.GetAttribute("Rfc"), esperado.ReceptorRfc, StringComparison.Ordinal)
            && decimal.TryParse(raiz.GetAttribute("Total"), System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var total)
            && esperado.TotalCoincide(total);
        if (coincide)
        {
            motivo = string.Empty;
        }

        return coincide;
    }

    /// <summary>Motivo cuando el XML timbrado no es de este comprobante (serie, folio, receptor o total distintos).</summary>
    public const string MotivoOtroComprobante = "La serie, el folio, el RFC del receptor o el total del XML no son los del comprobante.";

    /// <summary>El atributo <c>Sello</c> de nuestro XML sellado.</summary>
    public static string SelloDe(ReadOnlySpan<byte> sellado)
    {
        var documento = new XmlDocument { XmlResolver = null };
        using var flujo = new MemoryStream(sellado.ToArray());
        using var lector = XmlReader.Create(flujo, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        documento.Load(lector);
        return documento.DocumentElement?.GetAttribute("Sello") ?? string.Empty;
    }
}
