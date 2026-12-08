using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>La respuesta de una ruta. El texto no se registra jamás.</summary>
public sealed record Respuesta(HttpStatusCode Estado, JsonElement? Cuerpo, string Texto)
{
    public bool Correcta => (int)Estado is >= 200 and < 300;

    public string? TextoDe(string propiedad) => Cuerpo is { ValueKind: JsonValueKind.Object } c && c.TryGetProperty(propiedad, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    public Guid Id => Cuerpo is { ValueKind: JsonValueKind.Object } c && c.TryGetProperty("id", out var p) && p.TryGetGuid(out var g) ? g : Guid.Empty;

    /// <summary>El código de error de regla del cuerpo, si lo hay (<c>codigo</c> o <c>error.codigo</c>).</summary>
    public string? CodigoDeError
    {
        get
        {
            if (Cuerpo is not { ValueKind: JsonValueKind.Object } c)
            {
                return null;
            }

            if (c.TryGetProperty("codigo", out var codigo) && codigo.ValueKind == JsonValueKind.String)
            {
                return codigo.GetString();
            }

            return c.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object && error.TryGetProperty("codigo", out var interno) && interno.ValueKind == JsonValueKind.String
                ? interno.GetString()
                : null;
        }
    }
}

/// <summary>Una ruta no respondió como se esperaba: el registro dice ruta, código de error y paso (código de salida 4).</summary>
public sealed class FallaDeRutaException(string paso, string ruta, HttpStatusCode estado, string? codigo)
    : Exception($"Falló el paso «{paso}» en {ruta}: {(int)estado} {codigo}")
{
    public string Paso { get; } = paso;

    public string Ruta { get; } = ruta;

    public HttpStatusCode Estado { get; } = estado;

    public string? Codigo { get; } = codigo;
}

/// <summary>Una sesión abierta: la PC que la firmó y su token. Los tokens son secretos y solo viven aquí.</summary>
public sealed class SesionDeApi(PcEnMemoria pc, string acceso)
{
    public PcEnMemoria Pc { get; } = pc;

    public string Acceso { get; } = acceso;
}

/// <summary>
/// El cliente HTTP en memoria contra el servidor real (SPEC-DEMO-001 R1): cada llamada lleva sesión, <c>X-Dispositivo</c> y, donde la ruta lo admite,
/// <c>Idempotency-Key</c>. Cada llamada adelanta el reloj unos milisegundos para que las fechas y los UUIDv7 avancen sin retroceder (R3).
/// </summary>
public sealed class ClienteDeApi(HttpClient http, RelojDeGeneracion reloj, RegistroDeGeneracion registro, Secretos secretos, int semilla)
{
    public const string Base = "/api/v1";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Respuesta> EnviarAsync(
        HttpMethod metodo, string paso, string ruta, object? cuerpo = null, SesionDeApi? sesion = null, string? claveIdempotente = null, bool exigirExito = true, Guid? dispositivo = null)
    {
        var url = Base + ruta;
        using var peticion = new HttpRequestMessage(metodo, url);
        if (cuerpo is not null)
        {
            peticion.Content = new StringContent(JsonSerializer.Serialize(cuerpo, Json), Encoding.UTF8, "application/json");
        }

        var pc = sesion?.Pc.Id ?? dispositivo;
        if (pc is { } id)
        {
            peticion.Headers.TryAddWithoutValidation("X-Dispositivo", id.ToString());
        }

        if (sesion is not null)
        {
            peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + sesion.Acceso);
        }

        if (claveIdempotente is not null)
        {
            peticion.Headers.TryAddWithoutValidation("Idempotency-Key", claveIdempotente);
        }

        reloj.Avanzar(TimeSpan.FromMilliseconds(20));
        var reloj_ = Stopwatch.StartNew();
        using var respuesta = await http.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        reloj_.Stop();
        JsonElement? cuerpoJson = null;
        if (texto.Length > 0 && texto[0] is '{' or '[')
        {
            cuerpoJson = Analizar(texto);
        }

        var resultado = new Respuesta(respuesta.StatusCode, cuerpoJson, texto);
        registro.Escribir(paso, $"{metodo.Method} {url}", ((int)resultado.Estado).ToString(System.Globalization.CultureInfo.InvariantCulture), reloj_.ElapsedMilliseconds, resultado.Correcta ? null : resultado.CodigoDeError);
        if (exigirExito && !resultado.Correcta)
        {
            throw new FallaDeRutaException(paso, $"{metodo.Method} {url}", resultado.Estado, resultado.CodigoDeError);
        }

        return resultado;
    }

    /// <summary>Lee el JSON y devuelve una copia independiente del documento (que se libera); nulo si no es JSON válido.</summary>
    private static JsonElement? Analizar(string texto)
    {
        try
        {
            using var documento = JsonDocument.Parse(texto);
            return documento.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Envío multiparte con un archivo (paquetes de AUT).</summary>
    public async Task<Respuesta> PostArchivoAsync(string paso, string ruta, SesionDeApi sesion, string archivo, byte[] contenido, IReadOnlyDictionary<string, string> campos)
    {
        using var forma = new MultipartFormDataContent();
        foreach (var (k, v) in campos)
        {
            forma.Add(new StringContent(v), k);
        }

        forma.Add(new ByteArrayContent(contenido), "archivo", archivo);
        using var peticion = new HttpRequestMessage(HttpMethod.Post, Base + ruta) { Content = forma };
        peticion.Headers.TryAddWithoutValidation("X-Dispositivo", sesion.Pc.Id.ToString());
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + sesion.Acceso);
        peticion.Headers.TryAddWithoutValidation("Idempotency-Key", ClaveDe(paso));
        reloj.Avanzar(TimeSpan.FromMilliseconds(20));
        var cronometro = Stopwatch.StartNew();
        using var respuesta = await http.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        cronometro.Stop();
        var cuerpo = texto.Length > 0 && texto[0] == '{' ? Analizar(texto) : null;
        var resultado = new Respuesta(respuesta.StatusCode, cuerpo, texto);
        registro.Escribir(paso, "POST " + Base + ruta, ((int)resultado.Estado).ToString(System.Globalization.CultureInfo.InvariantCulture), cronometro.ElapsedMilliseconds, resultado.Correcta ? null : resultado.CodigoDeError);
        return resultado.Correcta ? resultado : throw new FallaDeRutaException(paso, "POST " + Base + ruta, resultado.Estado, resultado.CodigoDeError);
    }

    public Task<Respuesta> PostAsync(string paso, string ruta, object? cuerpo, SesionDeApi sesion, bool idempotente = true, bool exigirExito = true) =>
        EnviarAsync(HttpMethod.Post, paso, ruta, cuerpo ?? new { }, sesion, idempotente ? ClaveDe(paso) : null, exigirExito);

    public Task<Respuesta> PutAsync(string paso, string ruta, object cuerpo, SesionDeApi sesion, bool idempotente = true, bool exigirExito = true) =>
        EnviarAsync(HttpMethod.Put, paso, ruta, cuerpo, sesion, idempotente ? ClaveDe(paso) : null, exigirExito);

    public Task<Respuesta> GetAsync(string paso, string ruta, SesionDeApi sesion, bool exigirExito = true) =>
        EnviarAsync(HttpMethod.Get, paso, ruta, null, sesion, null, exigirExito);

    /// <summary>Clave de idempotencia determinista por semilla y paso (1 a 64 caracteres ASCII): repetir el paso repite la respuesta, no el documento.</summary>
    public string ClaveDe(string paso)
    {
        var clave = $"demo-{semilla}-{paso}";
        if (clave.Length <= 64)
        {
            return clave;
        }

        var resumen = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(clave)))[..24];
        return $"demo-{semilla}-{resumen}";
    }

    /// <summary>Abre sesión con desafío firmado (SPEC-DEMO-001 instalacion-reloj §4 punto 5).</summary>
    public async Task<(SesionDeApi Sesion, bool DebeCambiarContrasena)> IniciarSesionAsync(string paso, string nombreAcceso, string contrasena, PcEnMemoria pc)
    {
        secretos.Agregar(contrasena);
        var desafio = await EnviarAsync(HttpMethod.Post, paso + ".desafio", "/syn/desafios", new { dispositivoId = pc.Id.ToString() }, dispositivo: pc.Id);
        var texto = desafio.TextoDe("desafio") ?? throw new FallaDeRutaException(paso, "/syn/desafios", desafio.Estado, "sin desafío");
        var inicio = await EnviarAsync(
            HttpMethod.Post, paso, "/core/sesiones", new { nombreAcceso, contrasena, dispositivo = new { id = pc.Id.ToString(), desafio = texto, firma = pc.Firmar(texto) } }, dispositivo: pc.Id);
        var tokens = inicio.Cuerpo!.Value.GetProperty("tokens");
        var acceso = secretos.Agregar(tokens.GetProperty("tokenAcceso").GetString()!);
        secretos.Agregar(tokens.GetProperty("tokenRenovacion").GetString()!);
        var debe = inicio.Cuerpo.Value.TryGetProperty("debeCambiarContrasena", out var d) && d.GetBoolean();
        return (new SesionDeApi(pc, acceso), debe);
    }
}
