using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;

/// <summary>
/// Configuración del adaptador de CFDI Express (SPEC-FIS-002 §5.3; <c>docs/herramientas/pac-sandbox.md</c>). Ninguna dirección ni llave va en el código: la dirección base sale de aquí y la
/// llave de un archivo cuya <b>ruta</b> se configura; el valor nunca se lee de la configuración. Solo el ambiente <c>test</c> (llaves <c>sk_test_</c>) mientras Ortega no decida otra cosa.
/// </summary>
public sealed record OpcionesDeCfdiExpress(Uri UrlBase, string ArchivoDeLlave, string Ambiente, TimeSpan Vigencia, TimeSpan Margen)
{
    /// <summary>Sección de la configuración.</summary>
    public const string Seccion = "Plataforma:Fiscal:CfdiExpress";

    /// <summary>El único ambiente admitido hoy (modo test del proveedor).</summary>
    public const string AmbienteDePruebas = "test";

    /// <summary>Margen antes de dar la clave por vencida (§6.2.1, T-H6). <b>Pendiente de dato</b>: 10 minutos es provisional (IT-415, recomendación del revisor).</summary>
    public const int MargenPorOmisionMinutos = 10;

    /// <summary>Verdadero solo si la configuración lo enciende (<c>Activo = true</c>). Apagado por omisión: sin esto el adaptador no se registra.</summary>
    public static bool EstaActivo(IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        return bool.TryParse(configuracion[Seccion + ":Activo"], out var activo) && activo;
    }

    /// <summary>Lee y valida. Con algún problema no hay opciones; los problemas nunca incluyen valores de la configuración.</summary>
    public static (OpcionesDeCfdiExpress? Opciones, IReadOnlyList<string> Problemas) Leer(IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        var s = configuracion.GetSection(Seccion);
        var problemas = new List<string>();

        Uri? url = null;
        if (!Uri.TryCreate(s["UrlBase"], UriKind.Absolute, out url) || url.Scheme != Uri.UriSchemeHttps)
        {
            problemas.Add("UrlBase: falta o no es una dirección https (§9).");
        }

        // Opcional desde IT-592: la llave sale de la credencial cifrada de la empresa; el archivo queda de respaldo (y para las pruebas del adaptador sin base).
        var archivo = s["ArchivoDeLlave"] ?? string.Empty;

        var ambiente = s["Ambiente"];
        if (!string.Equals(ambiente, AmbienteDePruebas, StringComparison.Ordinal))
        {
            problemas.Add("Ambiente: solo se admite «test».");
        }

        TimeSpan vigencia = default;
        if (!int.TryParse(s["VigenciaClaveHoras"], NumberStyles.None, CultureInfo.InvariantCulture, out var horas) || horas < 1)
        {
            problemas.Add("VigenciaClaveHoras: falta o no es un entero positivo (R1: 72).");
        }
        else
        {
            vigencia = TimeSpan.FromHours(horas);
        }

        var margen = TimeSpan.FromMinutes(MargenPorOmisionMinutos);
        if (s["MargenVigenciaMinutos"] is { } textoMargen)
        {
            if (!int.TryParse(textoMargen, NumberStyles.None, CultureInfo.InvariantCulture, out var minutos))
            {
                problemas.Add("MargenVigenciaMinutos: no es un entero sin signo.");
            }
            else
            {
                margen = TimeSpan.FromMinutes(minutos);
            }
        }

        if (vigencia > TimeSpan.Zero && margen >= vigencia)
        {
            problemas.Add("MargenVigenciaMinutos: debe ser menor que la vigencia.");
        }

        return problemas.Count > 0
            ? (null, problemas)
            : (new OpcionesDeCfdiExpress(url!, archivo!, ambiente!, vigencia, margen), problemas);
    }
}

/// <summary>
/// Lee la llave del archivo en cada llamada (rotación sin reiniciar; T-H1). Nunca la guarda, la registra ni la pone en un mensaje, ni siquiera su inicio. En el ambiente <c>test</c> rechaza toda
/// llave que no empiece con <c>sk_test_</c> (nunca <c>sk_live_</c>).
/// </summary>
public sealed class LectorDeLlave(string ruta, string ambiente)
{
    /// <summary>Prefijo de las llaves del modo test del proveedor (R7).</summary>
    public const string PrefijoDePruebas = "sk_test_";

    /// <summary>Devuelve la llave o, sin ella, un problema que no contiene nada del archivo.</summary>
    public (string? Llave, string? Problema) Leer()
    {
        string contenido;
        try
        {
            contenido = File.ReadAllText(ruta).Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (null, "No se pudo leer el archivo de la llave del proveedor.");
        }

        if (!string.Equals(ambiente, OpcionesDeCfdiExpress.AmbienteDePruebas, StringComparison.Ordinal)
            || !contenido.StartsWith(PrefijoDePruebas, StringComparison.Ordinal)
            || contenido.Length == PrefijoDePruebas.Length
            || !contenido.All(c => c is > ' ' and < (char)127))
        {
            return (null, "La llave del proveedor no corresponde al ambiente de pruebas.");
        }

        return (contenido, null);
    }
}
