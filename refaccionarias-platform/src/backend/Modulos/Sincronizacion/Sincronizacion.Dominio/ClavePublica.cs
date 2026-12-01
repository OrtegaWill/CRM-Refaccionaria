using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Plataforma.Sincronizacion.Dominio;

/// <summary>
/// La clave pública de una PC: un JWK de curva elíptica P-256 (<c>kty</c>, <c>crv</c>, <c>x</c>, <c>y</c>) como lo exporta WebCrypto
/// (ADR-016). El servidor guarda solo esto, nunca un secreto. La firma es ECDSA P-256 con SHA-256 en formato IEEE P1363 (r‖s, 64
/// bytes), la que produce WebCrypto.
/// </summary>
public sealed class ClavePublica
{
    private const int LongitudDeCoordenada = 32;
    private const int LongitudDeFirma = 64;

    private ClavePublica(string jwk, ECParameters parametros)
    {
        Jwk = jwk;
        Parametros = parametros;
    }

    /// <summary>El JWK canónico (<c>crv</c>, <c>kty</c>, <c>x</c>, <c>y</c>, en ese orden), que es lo que se guarda.</summary>
    public string Jwk { get; }

    private ECParameters Parametros { get; }

    /// <summary>Valida y crea la clave desde sus cuatro campos. Nulo si no es una clave P-256 válida (el punto debe estar en la curva).</summary>
    public static ClavePublica? Crear(string? kty, string? crv, string? x, string? y)
    {
        if (kty != "EC" || crv != "P-256")
        {
            return null;
        }

        var bx = Decodificar(x, LongitudDeCoordenada);
        var by = Decodificar(y, LongitudDeCoordenada);
        if (bx is null || by is null)
        {
            return null;
        }

        var parametros = new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = bx, Y = by } };
        try
        {
            using var ecdsa = ECDsa.Create(parametros);
            _ = ecdsa.ExportParameters(false);
        }
        catch (Exception ex) when (ex is CryptographicException or PlatformNotSupportedException)
        {
            // En Windows (CNG) un punto fuera de la curva lanza PlatformNotSupportedException en vez de CryptographicException.
            return null;
        }

        var jwk = JsonSerializer.Serialize(new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["crv"] = "P-256",
            ["kty"] = "EC",
            ["x"] = Base64Url.EncodeToString(bx),
            ["y"] = Base64Url.EncodeToString(by),
        });
        return new ClavePublica(jwk, parametros);
    }

    /// <summary>Lee la clave guardada. Nulo si el texto no es un JWK válido.</summary>
    public static ClavePublica? Leer(string? jwk)
    {
        if (string.IsNullOrWhiteSpace(jwk))
        {
            return null;
        }

        try
        {
            using var documento = JsonDocument.Parse(jwk);
            var raiz = documento.RootElement;
            return Crear(Texto(raiz, "kty"), Texto(raiz, "crv"), Texto(raiz, "x"), Texto(raiz, "y"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Verifica la firma de <paramref name="texto"/> (sus bytes UTF-8) con SHA-256 y formato P1363. La firma viene en base64url.
    /// Cualquier forma incorrecta (base64 inválido, largo distinto de 64 bytes) es una firma inválida, no una excepción.
    /// </summary>
    public bool VerificarFirma(string texto, string? firmaBase64Url)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var firma = Decodificar(firmaBase64Url, LongitudDeFirma);
        if (firma is null)
        {
            return false;
        }

        try
        {
            using var ecdsa = ECDsa.Create(Parametros);
            return ecdsa.VerifyData(
                Encoding.UTF8.GetBytes(texto), firma, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static string? Texto(JsonElement objeto, string nombre) =>
        objeto.ValueKind == JsonValueKind.Object && objeto.TryGetProperty(nombre, out var valor) && valor.ValueKind == JsonValueKind.String
            ? valor.GetString()
            : null;

    /// <summary>Base64url sin relleno de exactamente <paramref name="largo"/> bytes; nulo si no lo es.</summary>
    private static byte[]? Decodificar(string? texto, int largo)
    {
        if (string.IsNullOrEmpty(texto) || texto.Length > 128)
        {
            return null;
        }

        try
        {
            var bytes = Base64Url.DecodeFromChars(texto);
            return bytes.Length == largo ? bytes : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
