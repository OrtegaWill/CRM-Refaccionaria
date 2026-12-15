using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-646 (SPEC-SYN-003 §8.7): el central sirve los archivos del portal. Índice ficticio en una carpeta temporal, sin compilar Angular (D3).
/// Cubre las mutaciones 1 a 6 de la ficha; la 7 (<c>inlineCritical</c>) la cubre <c>frontend/herramientas/portal-csp.prueba.mjs</c>.
/// </summary>
public sealed class PortalArchivosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private const string Marca = "INDICE-PORTAL-646";
    private const string Secreto = "SECRETO-FUERA-646";

    // Guion del tema con el mismo formato que el índice real (literal propio de la prueba, L4).
    private const string GuionDelTema = "\n      (function () {\n        document.documentElement.classList.add('theme-light');\n      })();\n    ";

    private readonly DirectoryInfo _raiz = Directory.CreateTempSubdirectory("plataforma-portal-");

    public void Dispose() => _raiz.Delete(recursive: true);

    private string CarpetaConPortal()
    {
        var carpeta = Directory.CreateDirectory(Path.Combine(_raiz.FullName, "portal")).FullName;
        File.WriteAllText(
            Path.Combine(carpeta, "index.html"),
            "<!doctype html><html><head><title>" + Marca + "</title><script>" + GuionDelTema + "</script>"
            + "<script src=\"main-ABC.js\" type=\"module\"></script></head><body></body></html>");
        File.WriteAllText(Path.Combine(carpeta, "main-ABC.js"), "console.log('portal');");
        File.WriteAllText(Path.Combine(_raiz.FullName, "secreto.txt"), Secreto);
        return carpeta;
    }

    private Task<EscenarioCentral> CentralAsync(string rutaDelPortal) =>
        EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?>
        {
            ["Plataforma:Central:RutaDelPortal"] = rutaDelPortal,
        });

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static async Task<(int Estado, string Cuerpo, IHeaderDictionary Encabezados)> CrudoAsync(EscenarioCentral c, string ruta, string esquema = "https")
    {
        var contexto = await Servidor(c).SendAsync(ctx =>
        {
            ctx.Request.Method = HttpMethods.Get;
            ctx.Request.Scheme = esquema;
            ctx.Request.Host = new HostString("central.prueba.invalid");
            ctx.Request.Path = new PathString(ruta);
        });
        using var lector = new StreamReader(contexto.Response.Body);
        return (contexto.Response.StatusCode, await lector.ReadToEndAsync(), contexto.Response.Headers);
    }

    [Fact(Timeout = 120_000)]
    public async Task IT646_sirve_los_archivos_y_el_indice_sin_cache_con_politica_estricta_y_el_hash_del_guion_del_tema()
    {
        await using var c = await CentralAsync(CarpetaConPortal());

        var js = await c.Cliente.GetAsync(new Uri("/main-ABC.js", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, js.StatusCode);
        Assert.Equal("console.log('portal');", await js.Content.ReadAsStringAsync());
        Assert.Equal("nosniff", string.Join(',', js.Headers.GetValues("X-Content-Type-Options")));

        var indice = await c.Cliente.GetAsync(new Uri("/", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, indice.StatusCode);
        Assert.Contains(Marca, await indice.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal("no-cache", indice.Headers.CacheControl?.ToString());

        var politica = string.Join(';', indice.Headers.GetValues("Content-Security-Policy"));
        var directivas = politica.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var scripts = Assert.Single(directivas, d => d.StartsWith("script-src ", StringComparison.Ordinal));
        var hash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(GuionDelTema)));
        Assert.Contains("'sha256-" + hash + "'", scripts, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-inline", scripts, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-eval", scripts, StringComparison.Ordinal);
        Assert.DoesNotContain("*", scripts, StringComparison.Ordinal);
        Assert.DoesNotContain("http", scripts, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("default-src 'self'", directivas);
        Assert.Contains("object-src 'none'", directivas);

        // Sin incrustar en otros sitios (mutación 4), sin adivinar tipos y sin referencias externas.
        Assert.Contains("frame-ancestors 'none'", directivas);
        Assert.Equal("DENY", string.Join(',', indice.Headers.GetValues("X-Frame-Options")));
        Assert.Equal("nosniff", string.Join(',', indice.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-referrer", string.Join(',', indice.Headers.GetValues("Referrer-Policy")));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT646_una_navegacion_profunda_responde_el_indice_y_una_ruta_de_la_api_que_no_existe_sigue_en_404()
    {
        await using var c = await CentralAsync(CarpetaConPortal());

        // Mutación 2: una ruta profunda del portal no da 404.
        var profunda = await c.Cliente.GetAsync(new Uri("/sesiones", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, profunda.StatusCode);
        Assert.Contains(Marca, await profunda.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal("no-cache", profunda.Headers.CacheControl?.ToString());

        using var cabeza = new HttpRequestMessage(HttpMethod.Head, new Uri("/sucursales/123?x=1", UriKind.Relative));
        var head = await c.Cliente.SendAsync(cabeza);
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);

        // Mutación 1: /api desconocido no responde el índice.
        foreach (var ruta in new[] { "/api/v1/portal/no-existe", "/api/no-existe", "/API/v1/otra" })
        {
            var api = await c.Cliente.GetAsync(new Uri(ruta, UriKind.Relative));
            Assert.Equal(HttpStatusCode.NotFound, api.StatusCode);
            Assert.DoesNotContain(Marca, await api.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // Una escritura fuera de /api tampoco recibe el índice.
        using var post = new StringContent("{}", Encoding.UTF8, "application/json");
        var escritura = await c.Cliente.PostAsync(new Uri("/sesiones", UriKind.Relative), post);
        Assert.NotEqual(HttpStatusCode.OK, escritura.StatusCode);
        Assert.DoesNotContain(Marca, await escritura.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact(Timeout = 120_000)]
    public async Task IT646_no_sirve_archivos_fuera_de_la_carpeta_y_el_transporte_seguro_va_solo_en_https()
    {
        await using var c = await CentralAsync(CarpetaConPortal());

        // Mutación 5: la ruta se pone cruda en el servidor, sin la normalización del cliente HTTP.
        foreach (var ruta in new[] { "/../secreto.txt", "/..\\secreto.txt", "/a/../../secreto.txt" })
        {
            var (estado, cuerpo, _) = await CrudoAsync(c, ruta);
            Assert.DoesNotContain(Secreto, cuerpo, StringComparison.Ordinal);
            Assert.True(estado is 200 or 400 or 404, ruta + " respondió " + estado);
        }

        var (_, _, https) = await CrudoAsync(c, "/sesiones");
        Assert.StartsWith("max-age=", https.StrictTransportSecurity.ToString(), StringComparison.Ordinal);
        var (_, _, http) = await CrudoAsync(c, "/sesiones", "http");
        Assert.True(string.IsNullOrEmpty(http.StrictTransportSecurity.ToString()));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT646_sin_carpeta_el_central_arranca_y_sirve_solo_la_api()
    {
        // Mutación 6: la carpeta configurada no existe.
        await using var c = await CentralAsync(Path.Combine(_raiz.FullName, "no-existe"));

        var salud = await c.Cliente.GetAsync(new Uri("/api/v1/salud", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, salud.StatusCode);
        var navegacion = await c.Cliente.GetAsync(new Uri("/sesiones", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NotFound, navegacion.StatusCode);
    }
}
