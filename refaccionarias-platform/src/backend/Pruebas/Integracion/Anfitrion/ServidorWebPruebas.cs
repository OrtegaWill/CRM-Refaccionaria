using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>
/// La aplicación web y HTTPS del anfitrión (IT-021 punto 11; SPEC-INS-001 §8, DEC-111). No tocan la base: el anfitrión arranca sin
/// migraciones. Sin carpeta de la aplicación web no se sirve nada, y sin certificado el comportamiento es el de siempre.
/// </summary>
public sealed class ServidorWebPruebas : IDisposable
{
    private readonly DirectoryInfo _carpeta = Directory.CreateTempSubdirectory("plataforma-web-");

    public void Dispose() => _carpeta.Delete(recursive: true);

    private FabricaAnfitrion Fabrica(bool conWeb = true)
    {
        if (conWeb)
        {
            File.WriteAllText(Path.Combine(_carpeta.FullName, "index.html"), "<html>INDICE</html>");
            File.WriteAllText(Path.Combine(_carpeta.FullName, "app.js"), "console.log('app');");
        }

        return new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            ["Plataforma:Web:Ruta"] = _carpeta.FullName,
        });
    }

    [Fact(Timeout = 60_000)]
    public async Task INS001_el_anfitrion_sirve_los_archivos_de_la_aplicacion_web_en_el_mismo_origen()
    {
        using var fabrica = Fabrica();
        using var cliente = fabrica.CreateClient();

        var js = await cliente.GetAsync("/app.js");
        Assert.Equal(HttpStatusCode.OK, js.StatusCode);
        Assert.Equal("console.log('app');", await js.Content.ReadAsStringAsync());

        var indice = await cliente.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, indice.StatusCode);
        Assert.Contains("INDICE", await indice.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal("no-cache", indice.Headers.CacheControl?.ToString());
    }

    [Fact(Timeout = 60_000)]
    public async Task INS001_una_ruta_de_navegacion_que_no_es_archivo_ni_de_la_api_responde_index_html()
    {
        using var fabrica = Fabrica();
        using var cliente = fabrica.CreateClient();

        var respuesta = await cliente.GetAsync("/ventas/cobro/123?x=1");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains("INDICE", await respuesta.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact(Timeout = 60_000)]
    public async Task INS001_una_ruta_de_la_api_que_no_existe_sigue_respondiendo_404_de_la_api_y_no_el_indice()
    {
        using var fabrica = Fabrica();
        using var cliente = fabrica.CreateClient();

        var respuesta = await cliente.GetAsync("/api/v1/core/no-existe");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("INDICE", cuerpo, StringComparison.Ordinal);
        Assert.Contains("core.ruta.no_existe", cuerpo, StringComparison.Ordinal);
    }

    [Fact(Timeout = 60_000)]
    public async Task INS001_con_la_carpeta_inexistente_no_se_sirve_nada_y_la_api_funciona_igual()
    {
        using var fabrica = new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            ["Plataforma:Web:Ruta"] = Path.Combine(_carpeta.FullName, "no-existe"),
        });
        using var cliente = fabrica.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync("/")).StatusCode);
        // La API sigue atendiendo. No se llama a una ruta que toque la base: este anfitrión no tiene cadena de conexión, y un contexto de datos
        // creado con una cadena vacía fijaría en todo el proceso un formato de identificador distinto de Binary16 (ADR-014 D3).
        var api = await cliente.GetAsync("/api/v1/core/no-existe");
        Assert.Equal(HttpStatusCode.NotFound, api.StatusCode);
        Assert.Contains("core.ruta.no_existe", await api.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact(Timeout = 120_000)]
    public async Task INS001_kestrel_sirve_por_https_con_el_certificado_configurado()
    {
        var (pfx, contrasena, huella) = CrearCertificadoAutofirmado(_carpeta.FullName);
        File.WriteAllText(Path.Combine(_carpeta.FullName, "index.html"), "<html>INDICE</html>");
        var constructor = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Pruebas" });
        constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            ["Plataforma:Web:Ruta"] = _carpeta.FullName,
            ["Plataforma:Https:Certificado"] = pfx,
            ["Plataforma:Https:Contrasena"] = contrasena,
        });
        constructor.WebHost.UseUrls("https://127.0.0.1:0");
        await using var aplicacion = AnfitrionSucursal.Construir(constructor, []);
        await aplicacion.StartAsync();
        try
        {
            var direccion = aplicacion.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            string? huellaVista = null;
            using var manejador = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (_, certificado, _, _) =>
                {
                    huellaVista = certificado?.Thumbprint;
                    return true;
                },
            };
            using var cliente = new HttpClient(manejador);

            var respuesta = await cliente.GetAsync(new Uri(new Uri(direccion), "/pantalla"));

            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            Assert.Equal(huella, huellaVista);
            Assert.Contains("INDICE", await respuesta.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        finally
        {
            await aplicacion.StopAsync();
        }
    }

    [Fact(Timeout = 60_000)]
    public Task INS001_un_certificado_que_no_existe_detiene_el_arranque_con_un_mensaje_claro()
    {
        var constructor = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Pruebas" });
        constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            ["Plataforma:Https:Certificado"] = Path.Combine(_carpeta.FullName, "no-existe.pfx"),
        });

        var error = Assert.Throws<InvalidOperationException>(() => { _ = AnfitrionSucursal.Construir(constructor, []); });

        Assert.Contains("Plataforma:Https:Certificado", error.Message, StringComparison.Ordinal);
        return Task.CompletedTask;
    }

    private static (string Pfx, string Contrasena, string Huella) CrearCertificadoAutofirmado(string carpeta)
    {
        using var clave = RSA.Create(2048);
        var peticion = new CertificateRequest("CN=localhost", clave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificado = peticion.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var contrasena = "p-" + Guid.NewGuid().ToString("N");
        var ruta = Path.Combine(carpeta, "prueba.pfx");
        File.WriteAllBytes(ruta, certificado.Export(X509ContentType.Pfx, contrasena));
        return (ruta, contrasena, certificado.Thumbprint);
    }
}
