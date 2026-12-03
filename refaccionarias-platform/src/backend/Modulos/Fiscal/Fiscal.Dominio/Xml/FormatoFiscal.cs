using System.Globalization;
using Plataforma.Fiscal.Dominio.Armado;

namespace Plataforma.Fiscal.Dominio.Xml;

/// <summary>Cómo se escribe cada valor en el XML y en la cadena original: una sola vez, para que los dos digan lo mismo.</summary>
internal static class FormatoFiscal
{
    public const string Version = "4.0";
    public const string Moneda = "MXN";

    public static string Texto(string valor) => string.Join(' ', valor.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static string Importe(decimal valor, int decimales) => valor.ToString("F" + decimales.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    public static string Dinero(decimal valor) => Importe(valor, 2);

    public static string Fecha(DateTime fecha) => fecha.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

    public static string TipoDeFactor(TrasladoDeConcepto t) => t.TipoFactor;

    public static string? Tasa(decimal? tasa) => tasa?.ToString("F6", CultureInfo.InvariantCulture);
}
