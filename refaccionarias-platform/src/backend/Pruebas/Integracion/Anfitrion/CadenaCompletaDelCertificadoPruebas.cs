using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>
/// IT-1268, CA-34 (parte del servidor; acta del paso 0, punto 2b): con un certificado público la PC solo tiene la raíz, así que el servidor debe
/// entregar la hoja <b>y su intermedio</b>, sin descargar nada, y seguir entregándolos cuando el PFX se renueva con otro intermedio. Kestrel real
/// en <c>127.0.0.1:0</c>; raíz, intermedios y hojas se generan en memoria. Ninguna hoja lleva la dirección del intermedio (AIA): una prueba con AIA
/// pasaría aunque el servidor entregara solo la hoja. No tocan la base. Datos ficticios.
/// </summary>
public sealed class CadenaCompletaDelCertificadoPruebas : IDisposable
{
    private readonly DirectoryInfo _carpeta = Directory.CreateTempSubdirectory("plataforma-it1268-");

    public void Dispose() => _carpeta.Delete(recursive: true);

    private sealed class Cadena : IDisposable
    {
        private readonly RSA _claveRaiz = RSA.Create(2048);
        private readonly RSA _claveIntermedio = RSA.Create(2048);

        public Cadena(string nombre)
        {
            var raiz = new CertificateRequest("CN=Raiz ficticia " + nombre, _claveRaiz, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            raiz.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 1, true));
            raiz.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
            Raiz = raiz.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-5), DateTimeOffset.UtcNow.AddDays(3650));
            var intermedio = new CertificateRequest("CN=Intermedio ficticio " + nombre, _claveIntermedio, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            intermedio.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            intermedio.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
            using var sinLlave = intermedio.Create(Raiz, DateTimeOffset.UtcNow.AddDays(-4), DateTimeOffset.UtcNow.AddDays(3000), RandomNumberGenerator.GetBytes(8));
            Intermedio = sinLlave.CopyWithPrivateKey(_claveIntermedio);
        }

        public X509Certificate2 Raiz { get; }

        public X509Certificate2 Intermedio { get; }

        /// <summary>Un PFX con la hoja (y su llave) más el intermedio, sin la raíz; la hoja vence en los días dados.</summary>
        public byte[] PfxConIntermedio(int dias, string contrasena, bool incluirIntermedio = true)
        {
            using var clave = RSA.Create(2048);
            var peticion = new CertificateRequest("CN=127.0.0.1", clave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            peticion.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            var nombres = new SubjectAlternativeNameBuilder();
            nombres.AddIpAddress(IPAddress.Loopback);
            peticion.CertificateExtensions.Add(nombres.Build());
            using var sinLlave = peticion.Create(Intermedio, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(dias), RandomNumberGenerator.GetBytes(8));
            using var hoja = sinLlave.CopyWithPrivateKey(clave);
            var coleccion = new X509Certificate2Collection { hoja };
            if (incluirIntermedio)
            {
                coleccion.Add(X509CertificateLoader.LoadCertificate(Intermedio.RawData));
            }

            return coleccion.Export(X509ContentType.Pfx, contrasena)!;
        }

        public void Dispose()
        {
            Raiz.Dispose();
            Intermedio.Dispose();
            _claveRaiz.Dispose();
            _claveIntermedio.Dispose();
        }
    }

    private static async Task<WebApplication> IniciarAsync(string pfx, string contrasena)
    {
        var constructor = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Pruebas" });
        constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            ["Plataforma:Https:Certificado"] = pfx,
            ["Plataforma:Https:Contrasena"] = contrasena,
        });
        constructor.WebHost.UseUrls("https://127.0.0.1:0");
        var aplicacion = AnfitrionSucursal.Construir(constructor, []);
        await aplicacion.StartAsync();
        return aplicacion;
    }

    /// <summary>
    /// Una conexión nueva de una PC que solo confía en la raíz dada y no sale a internet. Devuelve los errores de la validación (ninguno si la
    /// cadena se armó con lo que mandó el servidor) y cuántos certificados mandó.
    /// </summary>
    private static async Task<(SslPolicyErrors Errores, int Mandados, HttpStatusCode Estado)> ConectarAsync(WebApplication aplicacion, X509Certificate2 raiz)
    {
        var direccion = aplicacion.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        var errores = SslPolicyErrors.None;
        var mandados = 0;
        var politica = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
        politica.CustomTrustStore.Add(raiz);
        using var manejador = new SocketsHttpHandler();
        manejador.SslOptions.CertificateChainPolicy = politica;
        manejador.SslOptions.RemoteCertificateValidationCallback = (_, recibido, cadena, e) =>
        {
            errores = e;
            // Los elementos de la cadena que armó el sistema con lo mandado: hoja + intermedio (+ la raíz de confianza).
            mandados = cadena?.ChainElements.Count(x => x.Certificate.Subject != x.Certificate.Issuer) ?? 0;
            return e == SslPolicyErrors.None;
        };
        using var cliente = new HttpClient(manejador);
        try
        {
            using var respuesta = await cliente.GetAsync(new Uri(new Uri(direccion), "/pantalla"));
            return (errores, mandados, respuesta.StatusCode);
        }
        catch (HttpRequestException)
        {
            return (errores, mandados, 0);
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task CA_34_una_pc_que_solo_tiene_la_raiz_arma_la_cadena_con_el_intermedio_que_manda_el_servidor()
    {
        using var cadena = new Cadena("a");
        var pfx = Path.Combine(_carpeta.FullName, "servidor.pfx");
        await File.WriteAllBytesAsync(pfx, cadena.PfxConIntermedio(60, "p-1"));
        await using var aplicacion = await IniciarAsync(pfx, "p-1");
        try
        {
            var (errores, mandados, _) = await ConectarAsync(aplicacion, cadena.Raiz);

            Assert.Equal(SslPolicyErrors.None, errores);
            Assert.Equal(2, mandados);
        }
        finally
        {
            await aplicacion.StopAsync();
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task CA_34_la_renovacion_con_otro_intermedio_se_sirve_con_el_nuevo_sin_reiniciar()
    {
        using var vieja = new Cadena("vieja");
        using var nueva = new Cadena("nueva");
        var pfx = Path.Combine(_carpeta.FullName, "servidor.pfx");
        await File.WriteAllBytesAsync(pfx, vieja.PfxConIntermedio(30, "p-2"));
        await using var aplicacion = await IniciarAsync(pfx, "p-2");
        try
        {
            Assert.Equal(SslPolicyErrors.None, (await ConectarAsync(aplicacion, vieja.Raiz)).Errores);

            var temporal = pfx + ".nuevo";
            await File.WriteAllBytesAsync(temporal, nueva.PfxConIntermedio(60, "p-2"));
            File.Move(temporal, pfx, overwrite: true);

            var limite = System.Diagnostics.Stopwatch.StartNew();
            var errores = SslPolicyErrors.RemoteCertificateChainErrors;
            while (limite.Elapsed < TimeSpan.FromSeconds(15) && errores != SslPolicyErrors.None)
            {
                errores = (await ConectarAsync(aplicacion, nueva.Raiz)).Errores;
                await Task.Delay(200);
            }

            Assert.Equal(SslPolicyErrors.None, errores);
        }
        finally
        {
            await aplicacion.StopAsync();
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task CA_34_sin_el_intermedio_en_el_pfx_la_pc_con_solo_la_raiz_rechaza_la_cadena()
    {
        // Control de la propia prueba: si el servidor manda solo la hoja, la cadena no se arma. Así se sabe que las otras dos prueban algo.
        using var cadena = new Cadena("control");
        var pfx = Path.Combine(_carpeta.FullName, "servidor.pfx");
        await File.WriteAllBytesAsync(pfx, cadena.PfxConIntermedio(60, "p-3", incluirIntermedio: false));
        await using var aplicacion = await IniciarAsync(pfx, "p-3");
        try
        {
            var (errores, _, estado) = await ConectarAsync(aplicacion, cadena.Raiz);

            Assert.NotEqual(SslPolicyErrors.None, errores & SslPolicyErrors.RemoteCertificateChainErrors);
            Assert.Equal(0, (int)estado);
        }
        finally
        {
            await aplicacion.StopAsync();
        }
    }
}
