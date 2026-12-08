using System.Security.Cryptography;
using System.Text;

namespace Plataforma.Anfitrion.Sucursal.Idempotencia;

/// <summary>
/// Resumen del cuerpo de una petición con <c>Idempotency-Key</c> (SPEC-CORE-002 §6.3; IT-450 y DEC-252), versionado en <c>core_idempotencia.version_resumen</c>:
/// <list type="bullet">
/// <item>Versión 1, legada: SHA-256 sin sal de la consulta, un salto de línea y el cuerpo. Las filas guardadas antes de IT-450 se reconocen con ella hasta vencer.</item>
/// <item>Versión 2: HMAC-SHA256 con una llave derivada de la llave maestra del servidor (<see cref="Proposito"/>), sobre el propósito, el usuario, la ruta, la consulta y el
/// cuerpo. Sin la llave, que no está en la base, el resumen no sirve para adivinar por diccionario un cuerpo de poca entropía (contraseñas, PIN).</item>
/// </list>
/// En <c>multipart/form-data</c> cada aparición del separador del <c>Content-Type</c> cuenta como una marca fija (el navegador genera otro en cada envío).
/// </summary>
public static class ResumenDePeticion
{
    public const byte VersionLegada = 1;
    public const byte VersionHmac = 2;

    /// <summary>Propósito con que se deriva la llave del HMAC de la llave maestra.</summary>
    public const string Proposito = "core.idempotencia.v2";

    public static byte[] Legado(string? consulta, string? tipoDeContenido, ReadOnlySpan<byte> cuerpo)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        return Resumir(hash, consulta, tipoDeContenido, cuerpo);
    }

    public static byte[] Hmac(ReadOnlySpan<byte> llave, Guid usuarioId, string ruta, string? consulta, string? tipoDeContenido, ReadOnlySpan<byte> cuerpo)
    {
        ArgumentNullException.ThrowIfNull(ruta);
        if (llave.Length != 32)
        {
            throw new ArgumentException("La llave del HMAC mide 32 bytes.", nameof(llave));
        }

        using var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, llave);
        hmac.AppendData(Encoding.UTF8.GetBytes(Proposito));
        hmac.AppendData("\0"u8);
        hmac.AppendData(usuarioId.ToByteArray());
        hmac.AppendData("\0"u8);
        hmac.AppendData(Encoding.UTF8.GetBytes(ruta));
        hmac.AppendData("\0"u8);
        return Resumir(hmac, consulta, tipoDeContenido, cuerpo);
    }

    /// <summary>Compara dos resúmenes en tiempo constante.</summary>
    public static bool Coinciden(ReadOnlySpan<byte> guardado, ReadOnlySpan<byte> calculado) => CryptographicOperations.FixedTimeEquals(guardado, calculado);

    private static byte[] Resumir(IncrementalHash hash, string? consulta, string? tipoDeContenido, ReadOnlySpan<byte> bytes)
    {
        hash.AppendData(Encoding.UTF8.GetBytes(consulta ?? string.Empty));
        hash.AppendData("\n"u8);
        var separador = SeparadorMultipart(tipoDeContenido);
        if (separador is null)
        {
            hash.AppendData(bytes);
            return hash.GetHashAndReset();
        }

        var marca = "\0multipart-boundary\0"u8;
        while (true)
        {
            var i = bytes.IndexOf(separador);
            if (i < 0)
            {
                hash.AppendData(bytes);
                break;
            }

            hash.AppendData(bytes[..i]);
            hash.AppendData(marca);
            bytes = bytes[(i + separador.Length)..];
        }

        return hash.GetHashAndReset();
    }

    private static byte[]? SeparadorMultipart(string? tipoDeContenido)
    {
        if (string.IsNullOrWhiteSpace(tipoDeContenido)
            || !Microsoft.Net.Http.Headers.MediaTypeHeaderValue.TryParse(tipoDeContenido, out var tipo)
            || !tipo.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var valor = Microsoft.Net.Http.Headers.HeaderUtilities.RemoveQuotes(tipo.Boundary).ToString();
        return valor.Length == 0 ? null : Encoding.UTF8.GetBytes(valor);
    }
}
