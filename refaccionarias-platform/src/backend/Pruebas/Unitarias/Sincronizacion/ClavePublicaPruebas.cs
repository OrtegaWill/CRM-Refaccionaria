using System.Security.Cryptography;
using Plataforma.Sincronizacion.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Sincronizacion;

/// <summary>
/// Prueba de posesión (ADR-016, SPEC-SYN-001 §5; AC-SYN-01): verificación ECDSA P-256 con SHA-256 sobre los bytes UTF-8 del texto del
/// desafío, firma en IEEE P1363 y base64url. Los datos de dos de las pruebas son de ejemplo y no secretos: una clave pública y una firma.
/// </summary>
public sealed class ClavePublicaPruebas
{
    // Vector cruzado producido por WebCrypto (Node 26, crypto.subtle), no por .NET. Se generó con este guion:
    //
    //   import { webcrypto } from 'node:crypto';
    //   const { subtle } = webcrypto;
    //   const par = await subtle.generateKey({ name: 'ECDSA', namedCurve: 'P-256' }, true, ['sign', 'verify']);
    //   const jwk = await subtle.exportKey('jwk', par.publicKey);
    //   const desafio = Buffer.from(webcrypto.getRandomValues(new Uint8Array(32))).toString('base64url');
    //   const firma = Buffer.from(await subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, par.privateKey,
    //     new TextEncoder().encode(desafio))).toString('base64url');
    //   console.log({ x: jwk.x, y: jwk.y, desafio, firma });
    //
    // La interfaz (bibliotecas/nucleo/dispositivo/claves.ts, firmarDesafio) firma igual: mismo algoritmo, mismo texto, misma codificación.
    private const string X = "4UTWK_P1LgnY2RG1iBw1D38BzRioSBA-6rjA-DU3CdM";
    private const string Y = "FUOs1lAU_mTGYsc9UpybzNSMPY-s9FT0sIaDRBtOn48";
    private const string Desafio = "FD-ucLt_QyRNm_E7218fTbGr4KbcgY1669mTp5oi5P0";
    private const string Firma = "327JhH-MNHcK6j3MMIed2MlNF7c8PmuzvksTD6Jid2crvaU-yAg5bvMH-PcB-CgaGrP23RszXQE4fUtmP1tqzQ";

    [Fact]
    public void AC_SYN_01_una_firma_producida_por_WebCrypto_se_verifica_con_la_clave_publica_en_JWK()
    {
        var clave = ClavePublica.Crear("EC", "P-256", X, Y);

        Assert.NotNull(clave);
        Assert.True(clave.VerificarFirma(Desafio, Firma));
    }

    [Fact]
    public void AC_SYN_01_la_firma_de_WebCrypto_no_vale_para_otro_desafio_ni_alterada()
    {
        var clave = ClavePublica.Crear("EC", "P-256", X, Y)!;
        var alterada = (Firma[0] == 'A' ? 'B' : 'A') + Firma[1..];

        Assert.False(clave.VerificarFirma(Desafio[..^1] + (Desafio[^1] == 'A' ? 'B' : 'A'), Firma));
        Assert.False(clave.VerificarFirma(Desafio, alterada));
    }

    [Fact]
    public void AC_SYN_01_la_firma_de_WebCrypto_no_vale_con_la_clave_de_otra_PC()
    {
        using var otra = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var p = otra.ExportParameters(false);
        var clave = ClavePublica.Crear("EC", "P-256", System.Buffers.Text.Base64Url.EncodeToString(p.Q.X!), System.Buffers.Text.Base64Url.EncodeToString(p.Q.Y!))!;

        Assert.False(clave.VerificarFirma(Desafio, Firma));
    }

    [Fact]
    public void AC_SYN_01_una_firma_en_formato_DER_o_de_otro_largo_se_rechaza_sin_lanzar()
    {
        using var par = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var p = par.ExportParameters(false);
        var clave = ClavePublica.Crear("EC", "P-256", System.Buffers.Text.Base64Url.EncodeToString(p.Q.X!), System.Buffers.Text.Base64Url.EncodeToString(p.Q.Y!))!;
        var datos = System.Text.Encoding.UTF8.GetBytes(Desafio);

        var p1363 = par.SignData(datos, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var der = par.SignData(datos, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

        Assert.True(clave.VerificarFirma(Desafio, System.Buffers.Text.Base64Url.EncodeToString(p1363)));
        Assert.False(clave.VerificarFirma(Desafio, System.Buffers.Text.Base64Url.EncodeToString(der)));
        Assert.False(clave.VerificarFirma(Desafio, "no es base64url!"));
        Assert.False(clave.VerificarFirma(Desafio, null));
        Assert.False(clave.VerificarFirma(Desafio, string.Empty));
    }

    [Theory]
    [InlineData("RSA", "P-256", X, Y)]
    [InlineData("EC", "P-384", X, Y)]
    [InlineData("EC", "P-256", null, Y)]
    [InlineData("EC", "P-256", X, "corto")]
    [InlineData("EC", "P-256", "!!!", Y)]
    public void SPEC_SYN_001_5_un_JWK_que_no_es_EC_P256_de_dos_coordenadas_de_32_bytes_no_se_acepta(string? kty, string? crv, string? x, string? y)
    {
        Assert.Null(ClavePublica.Crear(kty, crv, x, y));
    }

    [Fact]
    public void SPEC_SYN_001_5_un_punto_que_no_esta_en_la_curva_no_se_acepta()
    {
        // Mismas coordenadas con la y cambiada: casi seguro fuera de la curva.
        Assert.Null(ClavePublica.Crear("EC", "P-256", X, X));
    }

    [Fact]
    public void SPEC_SYN_001_5_el_JWK_guardado_es_canonico_sin_la_clave_privada_y_se_puede_leer_de_nuevo()
    {
        var clave = ClavePublica.Crear("EC", "P-256", X, Y)!;

        Assert.Equal($"{{\"crv\":\"P-256\",\"kty\":\"EC\",\"x\":\"{X}\",\"y\":\"{Y}\"}}", clave.Jwk);
        Assert.NotNull(ClavePublica.Leer(clave.Jwk));
        Assert.True(ClavePublica.Leer(clave.Jwk)!.VerificarFirma(Desafio, Firma));
        Assert.Null(ClavePublica.Leer("{no es json"));
        Assert.Null(ClavePublica.Leer(null));
    }
}
