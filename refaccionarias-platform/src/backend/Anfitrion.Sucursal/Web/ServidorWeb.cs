using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Plataforma.Anfitrion.Sucursal.Configuracion;
using Plataforma.Compartido;

namespace Plataforma.Anfitrion.Sucursal.Web;

/// <summary>
/// La aplicación web y HTTPS del anfitrión (SPEC-INS-001 §8, DEC-111). El mismo origen sirve la API (<c>/api/…</c>) y la aplicación
/// web: los archivos estáticos salen de <c>wwwroot</c> (o de la carpeta configurada) y toda ruta de navegación que no es de la API ni
/// un archivo responde <c>index.html</c>, para que el enrutador de la aplicación web resuelva la ruta. Kestrel sirve por HTTPS con el
/// certificado configurado; sin certificado se conserva el comportamiento de desarrollo.
/// </summary>
public static class ServidorWeb
{
    private const string PrefijoDeLaApi = "/api";
    private const string Indice = "index.html";

    /// <summary>
    /// Configura el certificado de los puntos HTTPS de Kestrel. Con <c>Plataforma:Https:Certificado</c> (ruta PFX) y
    /// <c>Plataforma:Https:Contrasena</c>, o con <c>Plataforma:Https:Huella</c> (almacén de certificados de la máquina), todo punto
    /// HTTPS lo usa y pide, sin exigirlo, el certificado de cliente (<see cref="HuellaDeLaConexion"/>). Sin ninguno, no cambia nada. Un certificado que no existe o no se puede abrir detiene el arranque.
    /// Registra además <see cref="CertificadoDelServidor"/> (selector de Kestrel y recarga del PFX sin reinicio, IT-847) como <see cref="IVigenciaDelCertificado"/>: el vencimiento del certificado en uso, o nulo sin él.
    /// </summary>
    public static void ConfigurarHttps(WebApplicationBuilder constructor)
    {
        ArgumentNullException.ThrowIfNull(constructor);
        var https = LeerOpciones(constructor.Configuration).Https;
        var porArchivo = !string.IsNullOrWhiteSpace(https.Certificado);
        var porHuella = !string.IsNullOrWhiteSpace(https.Huella);
        if (!porArchivo && !porHuella)
        {
            constructor.Services.AddSingleton<IVigenciaDelCertificado>(new VigenciaDelCertificado(null));
            return;
        }

        if (porArchivo && porHuella)
        {
            throw new InvalidOperationException("Plataforma:Https: configure el certificado por archivo o por huella del almacén, no por los dos.");
        }

        var certificado = porArchivo ? CargarArchivo(https) : CargarDelAlmacen(https.Huella!);
        // El certificado de cliente se pide sin exigirlo: con él, la PC se identifica por su huella (ADR-018, IT-842); sin él, por el método anterior.
        constructor.WebHost.ConfigureKestrel(kestrel => kestrel.ConfigureHttpsDefaults(o =>
        {
            // Cada conexión nueva pide el certificado en uso: una renovación del PFX se toma sin reiniciar (IT-847).
            o.ServerCertificateSelector = (_, _) => kestrel.ApplicationServices.GetRequiredService<CertificadoDelServidor>().Actual;
            // Con intermedios en el PFX (certificado público, IT-1268), se entrega la cadena completa: el selector solo lleva la hoja.
            o.OnAuthenticate = (_, ssl) =>
            {
                var contexto = kestrel.ApplicationServices.GetRequiredService<CertificadoDelServidor>().Contexto;
                if (contexto is not null)
                {
                    ssl.ServerCertificateSelectionCallback = null;
                    ssl.ServerCertificate = null;
                    ssl.ServerCertificateContext = contexto;
                }
            };
            HuellaDeLaConexion.Configurar(o);
        }));
        var ruta = porArchivo ? https.Certificado : null;
        constructor.Services.AddSingleton(servicios => new CertificadoDelServidor(
            certificado, ruta, https.Contrasena, servicios.GetRequiredService<ILogger<CertificadoDelServidor>>()));
        constructor.Services.AddSingleton<IVigenciaDelCertificado>(servicios => servicios.GetRequiredService<CertificadoDelServidor>());
        constructor.Services.AddHostedService(servicios => servicios.GetRequiredService<CertificadoDelServidor>());
    }

    /// <summary>Sirve la aplicación web, si la carpeta existe, con respaldo a <c>index.html</c>. Va antes del canal de peticiones.</summary>
    public static void UsarAplicacionWeb(WebApplication aplicacion)
    {
        ArgumentNullException.ThrowIfNull(aplicacion);
        var configurada = LeerOpciones(aplicacion.Configuration).Web.Ruta;
        var ruta = string.IsNullOrWhiteSpace(configurada)
            ? Path.Combine(aplicacion.Environment.ContentRootPath, "wwwroot")
            : Path.GetFullPath(configurada, aplicacion.Environment.ContentRootPath);
        if (!Directory.Exists(ruta))
        {
            return;
        }

        var archivos = new PhysicalFileProvider(ruta);
        var opciones = new StaticFileOptions { FileProvider = archivos, OnPrepareResponse = SinCacheElIndice };
        var hayIndice = archivos.GetFileInfo(Indice).Exists;

        aplicacion.UseStaticFiles(opciones);
        if (hayIndice)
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

    private static OpcionesPlataforma LeerOpciones(IConfiguration configuracion)
    {
        var opciones = new OpcionesPlataforma();
        configuracion.GetSection(OpcionesPlataforma.Seccion).Bind(opciones);
        return opciones;
    }

    private static X509Certificate2 CargarArchivo(OpcionesHttps https)
    {
        if (!File.Exists(https.Certificado))
        {
            throw new InvalidOperationException("Plataforma:Https:Certificado: el archivo del certificado no existe.");
        }

        try
        {
            return X509CertificateLoader.LoadPkcs12FromFile(https.Certificado!, string.IsNullOrEmpty(https.Contrasena) ? null : https.Contrasena);
        }
        catch (System.Security.Cryptography.CryptographicException ex)
        {
            throw new InvalidOperationException("Plataforma:Https:Certificado: no se pudo abrir el certificado (¿contraseña incorrecta?).", ex);
        }
    }

    private static X509Certificate2 CargarDelAlmacen(string huella)
    {
        using var almacen = new X509Store(StoreName.My, StoreLocation.LocalMachine);
        almacen.Open(OpenFlags.ReadOnly);
        var encontrados = almacen.Certificates.Find(X509FindType.FindByThumbprint, huella.Replace(" ", string.Empty, StringComparison.Ordinal), validOnly: false);
        return encontrados.Count > 0
            ? encontrados[0]
            : throw new InvalidOperationException("Plataforma:Https:Huella: no hay un certificado con esa huella en el almacén de la máquina.");
    }

    private sealed record VigenciaDelCertificado(DateTimeOffset? VenceEn) : IVigenciaDelCertificado;
}
