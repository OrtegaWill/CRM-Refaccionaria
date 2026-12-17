using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Sincronizacion.Infraestructura;

/// <summary>El manejador HTTP con el que la sucursal habla al central. En producción valida el certificado como el sistema; no se configura.</summary>
public interface IManejadorDelCentral
{
    HttpMessageHandler Manejador { get; }
}

/// <summary>
/// El manejador de producción: valida el certificado del central como el sistema operativo (SPEC-SYN-002 §10). No expone ni acepta ningún
/// ajuste de validación: no hay forma de ignorar un certificado inválido.
/// </summary>
internal sealed class ManejadorDelCentral : IManejadorDelCentral, IDisposable
{
    private readonly SocketsHttpHandler _manejador = new() { AutomaticDecompression = DecompressionMethods.GZip };

    public HttpMessageHandler Manejador => _manejador;

    public void Dispose() => _manejador.Dispose();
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
