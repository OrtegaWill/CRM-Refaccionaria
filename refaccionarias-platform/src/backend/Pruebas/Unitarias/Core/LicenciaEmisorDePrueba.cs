using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>
/// Emisor de licencias para las pruebas de IT-585 (SPEC-SYN-004 §6). Genera sus llaves al correr: ninguna llave en el repositorio.
/// </summary>
internal sealed class LicenciaEmisorDePrueba : IDisposable
{
    public static readonly Guid Organizacion = Guid.Parse("0e000000-0000-0000-0000-000000000585");
    public static readonly DateTimeOffset Emision = new(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);

    public ECDsa Raiz { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    public ECDsa Reserva { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    public ECDsa Emisora { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public string LlaveId { get; } = "emision-1";

    public DateTimeOffset LlaveDesde { get; set; } = Emision.AddDays(-30);

    public DateTimeOffset LlaveHasta { get; set; } = Emision.AddDays(365);

    public static string Publica(ECDsa llave) => Convert.ToBase64String(llave.ExportSubjectPublicKeyInfo());

    public string[] Raices => [Publica(Raiz), Publica(Reserva)];

    public void Dispose()
    {
        Raiz.Dispose();
        Reserva.Dispose();
        Emisora.Dispose();
    }

    public static string Documento(long numero = 7, Guid? organizacion = null, DateTimeOffset? emitidaEn = null, string? derechos = null, int formato = 1)
    {
        var emitida = (emitidaEn ?? Emision).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
        return "{\"formato\":" + formato + ",\"licenciaId\":\"" + Guid.NewGuid() + "\",\"numero\":" + numero
            + ",\"organizacionId\":\"" + (organizacion ?? Organizacion) + "\",\"emitidaEn\":\"" + emitida + "\",\"horaDeEmision\":\"" + emitida
            + "\",\"derechos\":" + (derechos ?? "[{\"tipo\":\"limite\",\"codigo\":\"pcs\",\"valor\":5,\"alcance\":{\"nivel\":\"organizacion\",\"id\":\""
                + Organizacion + "\"},\"modalidad\":\"renta\",\"desde\":\"2026-12-15\",\"hasta\":\"2027-01-14\",\"graciaDias\":0}]")
            + ",\"contacto\":\"Llame a soporte\"}";
    }

    public static string Firmado(byte[] documento, ECDsa llave) =>
        "{\"documento\":\"" + Base64Url.EncodeToString(documento) + "\",\"firma\":\""
        + Base64Url.EncodeToString(llave.SignData(documento, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) + "\"}";

    public string Llave(ECDsa firmante) => Firmado(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
    {
        formato = 1,
        llaveId = LlaveId,
        publica = Publica(Emisora),
        desde = LlaveDesde.ToString("O"),
        hasta = LlaveHasta.ToString("O"),
    })), firmante);

    /// <summary>El archivo completo: documento firmado por la de emisión, que firma la raíz (o el firmante dado).</summary>
    public string Archivo(string documento, ECDsa? firmaDelDocumento = null, ECDsa? firmaDeLaLlave = null, string[]? anuladas = null, ECDsa? firmaDeAnuladas = null, int formatoDeAnuladas = 1)
    {
        var sobre = Firmado(Encoding.UTF8.GetBytes(documento), firmaDelDocumento ?? Emisora);
        var resto = ",\"emision\":" + Llave(firmaDeLaLlave ?? Raiz);
        if (anuladas is not null)
        {
            resto += ",\"anuladas\":" + Firmado(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { formato = formatoDeAnuladas, llaves = anuladas })), firmaDeAnuladas ?? Raiz);
        }

        return sobre[..^1] + resto + "}";
    }
}
