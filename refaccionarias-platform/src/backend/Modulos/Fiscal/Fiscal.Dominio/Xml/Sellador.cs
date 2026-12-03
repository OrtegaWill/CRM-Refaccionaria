using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Plataforma.Fiscal.Dominio.Armado;

namespace Plataforma.Fiscal.Dominio.Xml;

public sealed record ComprobanteSellado(string Xml, string CadenaOriginal, string Sello, string NoCertificado);

/// <summary>Sello digital local (S1, T2): SHA-256 con RSA sobre la cadena original en UTF-8, en base64. La llave se usa y se suelta; nada se guarda aquí.</summary>
public static class Sellador
{
    /// <summary>El número de certificado de 20 dígitos: los bytes del número de serie son los caracteres ASCII de los dígitos (así los emite el SAT).</summary>
    public static string NumeroDeCertificado(X509Certificate2 certificado)
    {
        ArgumentNullException.ThrowIfNull(certificado);
        return Encoding.ASCII.GetString(certificado.SerialNumberBytes.Span);
    }

    public static ComprobanteSellado Sellar(Comprobante comprobante, X509Certificate2 certificadoConLlave)
    {
        ArgumentNullException.ThrowIfNull(certificadoConLlave);
        using var rsa = certificadoConLlave.GetRSAPrivateKey() ?? throw new InvalidOperationException("El certificado no trae llave privada RSA.");
        var numero = NumeroDeCertificado(certificadoConLlave);
        var cadena = CadenaOriginal.De(comprobante, numero);
        var sello = Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(cadena), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        var xml = ConstructorDeXml.Construir(comprobante, numero, Convert.ToBase64String(certificadoConLlave.RawData), sello);
        return new ComprobanteSellado(xml, cadena, sello, numero);
    }

    public static bool Verificar(string cadenaOriginal, string selloBase64, X509Certificate2 certificado)
    {
        ArgumentNullException.ThrowIfNull(cadenaOriginal);
        ArgumentNullException.ThrowIfNull(selloBase64);
        ArgumentNullException.ThrowIfNull(certificado);
        using var rsa = certificado.GetRSAPublicKey();
        return rsa is not null && rsa.VerifyData(Encoding.UTF8.GetBytes(cadenaOriginal), Convert.FromBase64String(selloBase64), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }
}
