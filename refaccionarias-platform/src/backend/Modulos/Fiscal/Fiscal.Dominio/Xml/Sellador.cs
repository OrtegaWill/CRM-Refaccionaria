using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Validacion;

namespace Plataforma.Fiscal.Dominio.Xml;

public sealed record ComprobanteSellado(string Xml, string CadenaOriginal, string Sello, string NoCertificado);

/// <summary>El comprobante sellado, o los errores por los que no se selló: nunca las dos cosas.</summary>
public sealed record ResultadoDeSellado(ComprobanteSellado? Sellado, IReadOnlyList<ErrorFiscal> Errores);

/// <summary>Sello digital local (S1, T2): SHA-256 con RSA sobre la cadena original en UTF-8, en base64. La llave se usa y se suelta; nada se guarda aquí.</summary>
public static class Sellador
{
    /// <summary>El número de certificado de 20 dígitos: los bytes del número de serie son los caracteres ASCII de los dígitos (así los emite el SAT).</summary>
    public static string NumeroDeCertificado(X509Certificate2 certificado)
    {
        ArgumentNullException.ThrowIfNull(certificado);
        return Encoding.ASCII.GetString(certificado.SerialNumberBytes.Span);
    }

    /// <summary>Antes de firmar arma el XML y lo valida contra el esquema del SAT: lo que no lo cumple no se sella ni se entrega (punto 10).</summary>
    public static ResultadoDeSellado Sellar(Comprobante comprobante, X509Certificate2 certificadoConLlave)
    {
        ArgumentNullException.ThrowIfNull(comprobante);
        ArgumentNullException.ThrowIfNull(certificadoConLlave);
        var numero = NumeroDeCertificado(certificadoConLlave);
        if (numero.Length != 20 || !numero.All(char.IsAsciiDigit))
        {
            return new ResultadoDeSellado(null, [new ErrorFiscal(ValidadorDeEsquema.ErrorDeEsquema, "El número de serie del certificado no son 20 dígitos.")]);
        }

        var certificado = Convert.ToBase64String(certificadoConLlave.RawData);
        var errores = ValidadorDeEsquema.Validar(comprobante, numero, certificado);
        if (errores.Count > 0)
        {
            return new ResultadoDeSellado(null, errores);
        }

        using var rsa = certificadoConLlave.GetRSAPrivateKey() ?? throw new InvalidOperationException("El certificado no trae llave privada RSA.");
        var cadena = CadenaOriginal.De(comprobante, numero);
        var sello = Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(cadena), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        var xml = ConstructorDeXml.Construir(comprobante, numero, certificado, sello);
        return new ResultadoDeSellado(new ComprobanteSellado(xml, cadena, sello, numero), []);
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
