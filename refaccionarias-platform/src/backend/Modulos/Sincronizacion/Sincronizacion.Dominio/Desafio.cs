using System.Security.Cryptography;
using System.Text;

namespace Plataforma.Sincronizacion.Dominio;

/// <summary>
/// Desafío de la prueba de posesión (ADR-016, punto 2): 32 bytes aleatorios en base64url, de un solo uso y con 60 segundos de vida.
/// Solo se guarda su resumen SHA-256; el texto viaja una vez al cliente y vuelve firmado.
/// </summary>
public sealed class Desafio
{
    public const int Bytes = 32;
    public static readonly TimeSpan Vida = TimeSpan.FromSeconds(60);

    private Desafio()
    {
    }

    public Guid Id { get; private set; }

    public Guid PcId { get; private set; }

    public byte[] Resumen { get; private set; } = [];

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset VenceEn { get; private set; }

    public DateTimeOffset? ConsumidoEn { get; private set; }

    /// <summary>Dirección de red que lo pidió, mientras no se conteste con una firma válida; después queda nula (DEC-212, N-06).</summary>
    public string? Origen { get; private set; }

    public static string GenerarTexto() => System.Buffers.Text.Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(Bytes));

    public static byte[] Resumir(string texto) => SHA256.HashData(Encoding.UTF8.GetBytes(texto));

    /// <summary>El texto tiene la forma de un desafío: 43 caracteres base64url. Lo demás ni se busca en la base.</summary>
    public static bool TieneForma(string? texto) =>
        texto is { Length: 43 } && texto.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static Desafio Crear(Guid id, Guid pcId, string texto, string origen, DateTimeOffset ahora) =>
        new() { Id = id, PcId = pcId, Resumen = Resumir(texto), Origen = origen, CreadoEn = ahora, VenceEn = ahora + Vida };
}
