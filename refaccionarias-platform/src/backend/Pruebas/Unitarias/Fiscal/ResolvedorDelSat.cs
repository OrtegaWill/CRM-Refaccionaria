using System.Xml;
using Plataforma.Fiscal.Dominio.Validacion;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// Resuelve toda dirección <c>http://www.sat.gob.mx/…</c> contra los archivos oficiales guardados en <c>Fiscal/Sat</c> (ver <c>ORIGEN.md</c>). Cualquier otra dirección, o un archivo que falte,
/// hace fallar la prueba: nada se descarga nunca (SPEC-FIS-001 §6.1 punto 14).
/// </summary>
internal sealed class ResolvedorDelSat : XmlResolver
{
    public static string Raiz { get; } = Path.Combine(AppContext.BaseDirectory, "Fiscal", "Sat");

    public List<Uri> Pedidas { get; } = [];

    public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
    {
        ArgumentNullException.ThrowIfNull(absoluteUri);
        if (!string.Equals(absoluteUri.Host, "www.sat.gob.mx", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Sin red: la prueba no pide " + absoluteUri);
        }

        Pedidas.Add(absoluteUri);
        var ruta = Path.Combine(Raiz, absoluteUri.AbsolutePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

        // Los esquemas son los incrustados en producción; las hojas de transformación, las guardadas para pruebas.
        return ruta.EndsWith(".xsd", StringComparison.Ordinal) ? ValidadorDeEsquema.Abrir(absoluteUri.AbsolutePath.TrimStart('/')) : File.OpenRead(ruta);
    }

    public static Uri Direccion(string rutaDelSat) => new("http://www.sat.gob.mx/" + rutaDelSat);
}
