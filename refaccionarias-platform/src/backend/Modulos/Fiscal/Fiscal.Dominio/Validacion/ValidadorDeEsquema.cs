using System.Xml;
using System.Xml.Schema;
using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Xml;

namespace Plataforma.Fiscal.Dominio.Validacion;

/// <summary>
/// El XML contra el esquema oficial del SAT (SPEC-FIS-001 §6.1 punto 10; S2). Los <c>.xsd</c> van incrustados en el ensamblado (<c>Sat/ORIGEN.md</c>): nada se pide a la red.
/// El conjunto se compila una sola vez y se reutiliza.
/// </summary>
public static class ValidadorDeEsquema
{
    public const string ErrorDeEsquema = "fis.xml.no_cumple_esquema";

    private const string Sitio = "www.sat.gob.mx";
    private const string Raiz = "http://www.sat.gob.mx/sitio_internet/cfd/4/cfdv40.xsd";
    private const int ErroresQueSeListan = 5;

    // Marcadores para validar un comprobante que todavía no se sella: el esquema exige los tres atributos.
    private const string SinNumero = "00000000000000000000";
    private const string SinBytes = "AA==";

    private static readonly Lazy<XmlSchemaSet> Compilado = new(Compilar, LazyThreadSafetyMode.ExecutionAndPublication);

    public static XmlSchemaSet Esquemas => Compilado.Value;

    /// <summary>Abre un archivo oficial incrustado por su ruta (<c>sitio_internet/cfd/…</c>); si no está, falla.</summary>
    public static Stream Abrir(string ruta) =>
        typeof(ValidadorDeEsquema).Assembly.GetManifestResourceStream(ruta) ?? throw new FileNotFoundException("El archivo del SAT no está incrustado: " + ruta);

    public static IReadOnlyList<ErrorFiscal> Validar(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        var errores = new List<ErrorFiscal>();
        var ajustes = new XmlReaderSettings { ValidationType = ValidationType.Schema, Schemas = Esquemas, XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit };
        ajustes.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;
        ajustes.ValidationEventHandler += (_, e) =>
        {
            if (errores.Count < ErroresQueSeListan)
            {
                errores.Add(new ErrorFiscal(ErrorDeEsquema, e.Message));
            }
        };
        try
        {
            using var lector = XmlReader.Create(new StringReader(xml), ajustes);
            while (lector.Read())
            {
            }
        }
        catch (XmlException e)
        {
            errores.Add(new ErrorFiscal(ErrorDeEsquema, "El XML no está bien formado: " + e.Message));
        }

        return errores;
    }

    /// <summary>Arma el XML del comprobante y lo valida. Un texto sin limpiar se informa como error y el XML no se arma.</summary>
    public static IReadOnlyList<ErrorFiscal> Validar(Comprobante comprobante, string? noCertificado = null, string? certificadoBase64 = null)
    {
        ArgumentNullException.ThrowIfNull(comprobante);
        var textos = TextosDelComprobante.Validar(comprobante);
        return textos.Count > 0
            ? textos
            : Validar(ConstructorDeXml.Construir(comprobante, noCertificado ?? SinNumero, certificadoBase64 ?? SinBytes, SinBytes));
    }

    private static XmlSchemaSet Compilar()
    {
        var incrustados = new Incrustados();
        var conjunto = new XmlSchemaSet { XmlResolver = incrustados };
        var ajustes = new XmlReaderSettings { XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit };
        using (var archivo = Abrir(new Uri(Raiz).AbsolutePath.TrimStart('/')))
        using (var lector = XmlReader.Create(archivo, ajustes, Raiz))
        {
            conjunto.Add(ConstructorDeXml.EspacioCfdi, lector);
        }

        conjunto.Compile();
        return conjunto;
    }

    private sealed class Incrustados : XmlResolver
    {
        public override object GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
        {
            ArgumentNullException.ThrowIfNull(absoluteUri);
            return string.Equals(absoluteUri.Host, Sitio, StringComparison.Ordinal)
                ? Abrir(absoluteUri.AbsolutePath.TrimStart('/'))
                : throw new InvalidOperationException("El validador no usa la red: " + absoluteUri);
        }
    }
}
