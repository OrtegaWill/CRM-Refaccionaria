using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Plataforma.Core.Dominio;

/// <summary>
/// Token opaco de sesión (IT-005 P2): 32 bytes aleatorios en Base64 para URL. Lo único que se guarda es su resumen
/// SHA-256, así que quien lea la base no puede usar un token. No lleva datos ni permisos.
/// </summary>
public static class TokenOpaco
{
    public const int Bytes = 32;

    /// <summary>Largo del texto de un token: 32 bytes en Base64 para URL, sin relleno.</summary>
    public const int LongitudTexto = 43;

    /// <summary>Un token nuevo y su resumen. El token se entrega una sola vez; el resumen es lo que se guarda.</summary>
    public static (string Token, byte[] Resumen) Generar()
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(Bytes));
        return (token, Resumir(token));
    }

    public static byte[] Resumir(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return SHA256.HashData(Encoding.UTF8.GetBytes(token));
    }

    /// <summary>Descarta sin tocar la base lo que no puede ser un token: otra longitud u otros caracteres.</summary>
    public static bool TieneForma(string? token) =>
        token is { Length: LongitudTexto } && Base64Url.IsValid(token);
}
