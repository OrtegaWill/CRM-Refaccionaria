using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace Plataforma.Anfitrion.Central;

/// <summary>
/// Archivos del portal en el central (SPEC-SYN-003 §8.7; IT-646). Sirve la carpeta <c>Plataforma:Central:RutaDelPortal</c> (por omisión
/// <c>wwwroot</c>, relativa a la raíz del contenido) y responde <c>index.html</c> sin caché a toda navegación GET o HEAD fuera de <c>/api</c>, para
/// que el enrutador del portal resuelva la ruta; una ruta de <c>/api</c> que no existe sigue en 404. Sin carpeta, el central sirve solo la API,
/// como antes. Fuera de <c>/api</c> pone los encabezados estrictos: política de contenido sin scripts en línea ni de otros dominios (el guion
/// del tema del índice entra por su hash, calculado del índice al arrancar), sin incrustar en otros sitios, sin adivinar tipos, sin referencias
/// externas y, en HTTPS, transporte seguro. Código propio del central: no usa el anfitrión de la sucursal (D1).
/// </summary>
public static class ArchivosDelPortal
{
    public const string SeccionRutaDelPortal = "Plataforma:Central:RutaDelPortal";
    private const string PrefijoDeLaApi = "/api";
    private const string Indice = "index.html";

    /// <summary>Un guion en línea sin <c>src</c>: su contenido exacto es lo que se firma con el hash.</summary>
    private static readonly Regex GuionEnLinea = new(
        "<script\\b(?<atributos>[^>]*)>(?<contenido>.*?)</script\\s*>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex AtributoSrc = new(
        "(^|\\s)src\\s*=",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>Sirve el portal si su carpeta existe. Va después del canal y de la compresión, antes de las rutas.</summary>
    public static void Usar(WebApplication aplicacion)
    {
        ArgumentNullException.ThrowIfNull(aplicacion);
        var configurada = aplicacion.Configuration[SeccionRutaDelPortal];
        var ruta = Path.GetFullPath(string.IsNullOrWhiteSpace(configurada) ? "wwwroot" : configurada, aplicacion.Environment.ContentRootPath);
        if (!Directory.Exists(ruta))
        {
            return;
        }

        var archivos = new PhysicalFileProvider(ruta);
        var indice = archivos.GetFileInfo(Indice);
        var politica = Politica(indice.Exists ? HashesDeGuiones(File.ReadAllText(indice.PhysicalPath!, Encoding.UTF8)) : []);
        var opciones = new StaticFileOptions { FileProvider = archivos, OnPrepareResponse = SinCacheElIndice };

        aplicacion.Use(async (contexto, siguiente) =>
        {
            if (!contexto.Request.Path.StartsWithSegments(PrefijoDeLaApi, StringComparison.OrdinalIgnoreCase))
            {
                PonerEncabezados(contexto, politica);
            }

            await siguiente(contexto);
        });
        aplicacion.UseStaticFiles(opciones);
        if (indice.Exists)
        {
            aplicacion.Use(async (contexto, siguiente) =>
            {
                if (EsRutaDeNavegacion(contexto.Request))
                {
                    contexto.Request.Path = "/" + Indice;
                }

                await siguiente(contexto);
            });
            aplicacion.UseStaticFiles(opciones);
        }
    }

    /// <summary>
    /// La política de contenido: solo el mismo origen; scripts sin <c>'unsafe-inline'</c>, con los hashes de los guiones del índice. Los estilos
    /// admiten en línea porque Angular inserta los de los componentes (D2).
    /// </summary>
    internal static string Politica(IReadOnlyCollection<string> hashes)
    {
        var guiones = string.Concat(hashes.Select(h => " 'sha256-" + h + "'"));
        return "default-src 'self'; script-src 'self'" + guiones + "; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; "
            + "connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
    }

    /// <summary>SHA-256 en Base64 del contenido exacto de cada guion en línea (sin <c>src</c>) del índice.</summary>
    internal static IReadOnlyList<string> HashesDeGuiones(string html) =>
        GuionEnLinea.Matches(html)
            .Where(m => !AtributoSrc.IsMatch(m.Groups["atributos"].Value))
            .Select(m => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(m.Groups["contenido"].Value))))
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private static void PonerEncabezados(HttpContext contexto, string politica)
    {
        var encabezados = contexto.Response.Headers;
        encabezados.ContentSecurityPolicy = politica;
        encabezados.XFrameOptions = "DENY";
        encabezados.XContentTypeOptions = "nosniff";
        encabezados["Referrer-Policy"] = "no-referrer";
        if (contexto.Request.IsHttps)
        {
            encabezados.StrictTransportSecurity = "max-age=31536000; includeSubDomains";
        }
    }

    private static bool EsRutaDeNavegacion(HttpRequest peticion) =>
        (HttpMethods.IsGet(peticion.Method) || HttpMethods.IsHead(peticion.Method))
        && !peticion.Path.StartsWithSegments(PrefijoDeLaApi, StringComparison.OrdinalIgnoreCase);

    private static void SinCacheElIndice(StaticFileResponseContext contexto)
    {
        // El índice cambia con cada versión; los demás archivos llevan su huella en el nombre.
        if (string.Equals(contexto.File.Name, Indice, StringComparison.OrdinalIgnoreCase))
        {
            contexto.Context.Response.Headers.CacheControl = "no-cache";
        }
    }
}
