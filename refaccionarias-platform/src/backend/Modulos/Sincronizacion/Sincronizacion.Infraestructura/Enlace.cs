using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Sincronizacion.Infraestructura;

/// <summary>El manejador HTTP con el que la sucursal habla al central. En producción valida el certificado; no hay ajuste que lo desactive.</summary>
public interface IManejadorDelCentral
{
    HttpMessageHandler Manejador { get; }
}

/// <summary>
/// El manejador de producción (SPEC-SYN-002 §10, DEC-342). Sin el archivo de <see cref="Clave"/> valida el certificado del central como el
/// sistema operativo. Con el archivo, que guarda <c>confiar-central</c>, solo cuentan sus autoridades (una, o dos durante la rotación). Si el
/// archivo no se puede leer o trae algo que no es una autoridad, toda llamada falla y se registra: nunca vuelve al almacén del sistema.
/// No expone ni acepta ningún ajuste que ignore un certificado inválido. El archivo se lee una vez: <c>confiar-central</c> reinicia el servicio.
/// </summary>
internal sealed class ManejadorDelCentral : IManejadorDelCentral, IDisposable
{
    public const string Clave = "Plataforma:Sincronizacion:AutoridadDelCentral";

    private const int MaximoDeAutoridades = 2;
    private const string UsoDeServidor = "1.3.6.1.5.5.7.3.1";

    private readonly HttpMessageHandler _manejador;

    public ManejadorDelCentral(IConfiguration configuracion, ILogger<ManejadorDelCentral> registro)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        var ruta = configuracion[Clave];
        try
        {
            var autoridades = string.IsNullOrWhiteSpace(ruta) ? null : LeerAutoridades(ruta);
            var manejador = new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.GZip };
            if (autoridades is not null)
            {
                manejador.SslOptions.CertificateChainPolicy = PoliticaSoloCon(autoridades);
            }

            _manejador = manejador;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or FormatException or ArgumentException or NotSupportedException)
        {
            _manejador = new ManejadorDetenido(ruta!, ex, registro);
        }
    }

    public HttpMessageHandler Manejador => _manejador;

    public void Dispose() => _manejador.Dispose();

    /// <summary>Las autoridades del archivo, o nulo si no existe. Cualquier otra cosa (sin permiso, vacío, dañado, con algo más) lanza.</summary>
    private static X509Certificate2Collection? LeerAutoridades(string ruta)
    {
        string texto;
        try
        {
            // No se pregunta con File.Exists: respondería «no» también cuando falta permiso, y se volvería al almacén del sistema.
            texto = File.ReadAllText(ruta);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }

        var autoridades = new X509Certificate2Collection();
        var resto = texto.AsSpan();
        while (!resto.Trim().IsEmpty)
        {
            if (!PemEncoding.TryFind(resto, out var pem) || !resto[..pem.Location.Start].Trim().IsEmpty || !resto[pem.Label].SequenceEqual("CERTIFICATE"))
            {
                throw new FormatException("El archivo trae algo que no es un certificado en formato PEM.");
            }

            var autoridad = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(resto[pem.Base64Data].ToString()));
            if (!autoridad.Extensions.OfType<X509BasicConstraintsExtension>().Any(e => e.CertificateAuthority))
            {
                throw new FormatException("El archivo trae un certificado que no es una autoridad.");
            }

            _ = autoridades.Add(autoridad);
            resto = resto[pem.Location.End..];
        }

        return autoridades.Count is > 0 and <= MaximoDeAutoridades
            ? autoridades
            : throw new FormatException($"El archivo debe traer una o dos autoridades y trae {autoridades.Count}.");
    }

    /// <summary>Solo esas raíces, sin las del sistema. Sin revocación, porque la autoridad del central no la publica, y sin bajar nada de internet.</summary>
    private static X509ChainPolicy PoliticaSoloCon(X509Certificate2Collection autoridades)
    {
        var politica = new X509ChainPolicy
        {
            TrustMode = X509ChainTrustMode.CustomRootTrust,
            RevocationMode = X509RevocationMode.NoCheck,
            DisableCertificateDownloads = true,
        };
        _ = politica.ApplicationPolicy.Add(new Oid(UsoDeServidor));
        politica.CustomTrustStore.AddRange(autoridades);
        return politica;
    }

    /// <summary>Lo que queda con el archivo dañado: no abre ninguna conexión, y cada intento falla como «central no disponible» y se registra.</summary>
    private sealed class ManejadorDetenido(string ruta, Exception causa, ILogger registro) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            registro.LogError(
                causa,
                "El enlace con el central está detenido: el archivo de su autoridad ({Ruta}) no se puede usar. Corríjalo con confiar-central y reinicie el servicio.",
                ruta);
            throw new HttpRequestException("El archivo de la autoridad del central no se puede usar.", causa);
        }
    }
}

/// <summary>Cliente del enlace: rechaza cualquier dirección que no sea HTTPS antes de llamar, y lee la respuesta del alta.</summary>
internal sealed class ClienteDelCentral(IManejadorDelCentral manejador) : IClienteDelCentral
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<RespuestaDeAltaDelCentral> AltaAsync(Uri central, PeticionDeAltaAlCentral peticion, CancellationToken cancelacion)
    {
        try
        {
            return await EnviarAltaAsync(central, peticion, cancelacion);
        }
        catch (HttpRequestException ex)
        {
            // Los tipos de red no salen de Infraestructura (AC-SYN-03 precisado, SPEC-SYN-002 §7).
            throw new CentralNoDisponibleException("El central no está disponible.", ex);
        }
    }

    public Task<RespuestaDelCentral> LlamarAsync(Uri central, string ruta, string? token, string cuerpoJson, CancellationToken cancelacion) =>
        LlamarAsync(central, "POST", ruta, token, cuerpoJson, cancelacion);

    public async Task<RespuestaDelCentral> LlamarAsync(Uri central, string metodo, string ruta, string? token, string cuerpoJson, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(central);
        if (central.Scheme != Uri.UriSchemeHttps)
        {
            throw new CentralNoDisponibleException("El central solo se llama por HTTPS (SPEC-SYN-002 §10).");
        }

        try
        {
            using var http = new HttpClient(manejador.Manejador, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(60) };
            using var peticion = new HttpRequestMessage(new HttpMethod(metodo), new Uri(central.GetLeftPart(UriPartial.Authority) + central.AbsolutePath.TrimEnd('/') + "/api/v1/syn/enlace/" + ruta));
            using var comprimido = new MemoryStream();
            await using (var gzip = new System.IO.Compression.GZipStream(comprimido, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            {
                await gzip.WriteAsync(System.Text.Encoding.UTF8.GetBytes(cuerpoJson), cancelacion);
            }

            peticion.Content = new ByteArrayContent(comprimido.ToArray());
            peticion.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            peticion.Content.Headers.ContentEncoding.Add("gzip");
            if (token is not null)
            {
                peticion.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            }

            using var respuesta = await http.SendAsync(peticion, cancelacion);
            var texto = await respuesta.Content.ReadAsStringAsync(cancelacion);
            string? codigo = null;
            if (!respuesta.IsSuccessStatusCode && texto.StartsWith('{'))
            {
                try
                {
                    var raiz = JsonElement.Parse(texto);
                    codigo = raiz.TryGetProperty("codigo", out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;
                }
                catch (JsonException)
                {
                    // Sin código.
                }
            }

            var reintentar = respuesta.Headers.RetryAfter is { } espera
                ? espera.Delta ?? (espera.Date is { } fecha ? fecha - DateTimeOffset.UtcNow : null)
                : null;
            return new RespuestaDelCentral((int)respuesta.StatusCode, codigo, texto, reintentar);
        }
        catch (HttpRequestException ex)
        {
            throw new CentralNoDisponibleException("El central no está disponible.", ex);
        }
    }

    private async Task<RespuestaDeAltaDelCentral> EnviarAltaAsync(Uri central, PeticionDeAltaAlCentral peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(central);
        ArgumentNullException.ThrowIfNull(peticion);
        if (central.Scheme != Uri.UriSchemeHttps)
        {
            throw new CentralNoDisponibleException("El central solo se llama por HTTPS (SPEC-SYN-002 §10).");
        }

        using var http = new HttpClient(manejador.Manejador, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(30) };
        var destino = new Uri(central.GetLeftPart(UriPartial.Authority) + central.AbsolutePath.TrimEnd('/') + "/api/v1/syn/enlace/alta");
        var cuerpo = new
        {
            codigo = peticion.Codigo,
            clavePublica = new { kty = peticion.Kty, crv = peticion.Crv, x = peticion.X, y = peticion.Y },
            version = peticion.Version,
            identidad = peticion.Identidad,
        };
        using var respuesta = await http.PostAsJsonAsync(destino, cuerpo, Json, cancelacion);
        if (respuesta.StatusCode == HttpStatusCode.Created)
        {
            return new RespuestaDeAltaDelCentral(await respuesta.Content.ReadFromJsonAsync<AltaDeEnlaceDto>(Json, cancelacion), 201, null);
        }

        string? codigo = null;
        try
        {
            var raiz = JsonElement.Parse(await respuesta.Content.ReadAsStringAsync(cancelacion));
            codigo = raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty("codigo", out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;
        }
        catch (JsonException)
        {
            // Un cuerpo que no es JSON solo deja el estado.
        }

        return new RespuestaDeAltaDelCentral(null, (int)respuesta.StatusCode, codigo);
    }
}

/// <summary>
/// Guarda la clave privada del enlace en un archivo PEM (PKCS#8) dentro de la carpeta de datos del servidor, protegida como los demás
/// secretos del instalador (SPEC-INS-001 §6): en Linux con permiso 600; en Windows hereda la carpeta, que solo abren SYSTEM,
/// Administradores y la cuenta del servicio (DEC-212, N-02). Se escribe a un temporal y se mueve, para no dejar un archivo a medias.
/// Ruta: <c>Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace</c>, o <c>datos/enlace-central.key</c> junto al ejecutable.
/// </summary>
internal sealed class AlmacenDeClaveDelEnlace(IConfiguration configuracion) : IAlmacenDeClaveDelEnlace
{
    public const string Clave = "Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace";

    private string Ruta => configuracion[Clave] is { Length: > 0 } configurada
        ? Path.GetFullPath(configurada)
        : Path.Combine(AppContext.BaseDirectory, "datos", "enlace-central.key");

    public async Task<byte[]?> LeerAsync(CancellationToken cancelacion)
    {
        var ruta = Ruta;
        if (!File.Exists(ruta))
        {
            return null;
        }

        var texto = await File.ReadAllTextAsync(ruta, cancelacion);
        var pem = System.Security.Cryptography.PemEncoding.Find(texto);
        return Convert.FromBase64String(texto[pem.Base64Data]);
    }

    public async Task GuardarAsync(Guid enlaceId, byte[] pkcs8, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(pkcs8);
        var ruta = Ruta;
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        var temporal = ruta + ".tmp";
        var texto = new string(System.Security.Cryptography.PemEncoding.Write("PRIVATE KEY", pkcs8));
        // UnixCreateMode solo se aplica al crear: un temporal que quedó de un intento anterior se borra para que nazca con 600.
        File.Delete(temporal);
        var opciones = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            opciones.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        await using (var archivo = new FileStream(temporal, opciones))
        await using (var escritor = new StreamWriter(archivo))
        {
            await escritor.WriteAsync(texto.AsMemory(), cancelacion);
        }

        File.Move(temporal, ruta, overwrite: true);
        if (!OperatingSystem.IsWindows() && File.GetUnixFileMode(ruta) != (UnixFileMode.UserRead | UnixFileMode.UserWrite))
        {
            throw new IOException("La clave privada del enlace no quedó con permiso 600.");
        }
    }
}
