using PdfSharp.Fonts;

namespace Plataforma.Compartido.Pdf;

/// <summary>
/// La tipografía del PDF (DEC-154): Liberation Sans (OFL 1.1) incluida como recurso del ensamblado, para que el documento salga igual en Windows y en Linux sin pedirle fuentes al
/// sistema. Es única por proceso (PDFsharp solo admite un resolvedor global): la usan las cotizaciones de VEN y los reportes de REP. Usan solo esta familia, regular y negrita.
/// </summary>
public sealed class TipografiaDelPdf : IFontResolver
{
    public const string Familia = "Liberation Sans";
    private const string Regular = "LiberationSans-Regular";
    private const string Negrita = "LiberationSans-Bold";
    private static readonly object Candado = new();
    private static bool registrada;

    /// <summary>Registra la tipografía una sola vez en el proceso (PDFsharp solo admite un resolvedor global).</summary>
    public static void Registrar()
    {
        lock (Candado)
        {
            if (registrada)
            {
                return;
            }

            GlobalFontSettings.FontResolver = new TipografiaDelPdf();
            registrada = true;
        }
    }

    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic) =>
        new(bold ? Negrita : Regular);

    public byte[]? GetFont(string faceName)
    {
        using var flujo = typeof(TipografiaDelPdf).Assembly.GetManifestResourceStream(Recurso(faceName))
            ?? throw new InvalidOperationException($"Falta la tipografía incluida «{faceName}».");
        using var memoria = new MemoryStream();
        flujo.CopyTo(memoria);
        return memoria.ToArray();
    }

    private static string Recurso(string cara) =>
        typeof(TipografiaDelPdf).Assembly.GetManifestResourceNames().Single(n => n.EndsWith($"{cara}.ttf", StringComparison.Ordinal));
}
