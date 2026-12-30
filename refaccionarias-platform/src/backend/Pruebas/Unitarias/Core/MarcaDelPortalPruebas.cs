using Plataforma.Core.Aplicacion.Portal;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>
/// Marca del portal contra peticiones de otros sitios (SPEC-SYN-003 §8.2, IT-920). Los literales se calcularon fuera del código bajo prueba: HKDF-SHA256
/// (sal vacía, info «plataforma.portal.marca.v1», 32 bytes) y HMAC-SHA256 del token en UTF-8, en Base64Url sin relleno, con Python (hmac/hashlib) y
/// verificados con <c>openssl kdf</c> y <c>openssl dgst -mac HMAC</c>. Claves ficticias: bytes 0..31 y 100..131.
/// </summary>
public sealed class MarcaDelPortalPruebas
{
    private const string ClaveA = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";
    private const string ClaveB = "ZGVmZ2hpamtsbW5vcHFyc3R1dnd4eXp7fH1+f4CBgoM=";
    private const string Token1 = "token-ficticio-0001";
    private const string Token2 = "token-ficticio-0002";

    private static OpcionesDelPortal Con(string clave) => new() { ClaveAdicional = clave, LlaveDeSecretos = ClaveB };

    [Fact]
    public void BR_SYN_PORTAL_8_2_Derivar_devuelve_el_vector_calculado_aparte()
    {
        Assert.Equal("pUgHaaxHv7Ll9w8yoaVKDVI5l5H83a0vH_5HGmpzJ5A", MarcaDelPortal.Derivar(Con(ClaveA), Token1));
        Assert.Equal("QADeN27WFJE8eu81elNnVB6ClDWd2pc4jo2WXL0NApE", MarcaDelPortal.Derivar(Con(ClaveA), Token2));
        Assert.Equal("6kfMObZ9IM8NObCtUpwqaaeUSSzvmVmAoKUg9QTNx-8", MarcaDelPortal.Derivar(Con(ClaveB), Token1));
    }

    [Fact]
    public void BR_SYN_PORTAL_8_2_Es_determinista_y_cambia_con_token_o_clave()
    {
        var a = MarcaDelPortal.Derivar(Con(ClaveA), Token1);
        Assert.Equal(a, MarcaDelPortal.Derivar(Con(ClaveA), Token1));
        Assert.NotEqual(a, MarcaDelPortal.Derivar(Con(ClaveA), Token2));
        Assert.NotEqual(a, MarcaDelPortal.Derivar(Con(ClaveB), Token1));
        Assert.NotEqual(a, MarcaDelPortal.Derivar(Con(ClaveA), Token1.ToUpperInvariant()));
    }

    [Fact]
    public void BR_SYN_PORTAL_8_2_Es_Base64Url_sin_relleno_de_32_bytes()
    {
        var marca = MarcaDelPortal.Derivar(Con(ClaveA), Token1);
        Assert.DoesNotContain('+', marca);
        Assert.DoesNotContain('/', marca);
        Assert.DoesNotContain('=', marca);
        Assert.Equal(43, marca.Length);
    }

    [Fact]
    public void BR_SYN_PORTAL_8_2_No_es_la_derivada_de_recuperacion()
    {
        // Vector de la misma cuenta con el info de recuperación («portal.codigos-de-recuperacion.v1»), calculado aparte.
        const string conOtroInfo = "Vwb0Qxu57mLWiWKbARrIu5pYZ6BqyUTnlnru36q40gI";
        Assert.NotEqual(conOtroInfo, MarcaDelPortal.Derivar(Con(ClaveA), Token1));
    }

    [Fact]
    public void BR_SYN_PORTAL_8_2_Argumentos_nulos_lanzan_ArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => MarcaDelPortal.Derivar(null!, Token1));
        Assert.Throws<ArgumentNullException>(() => MarcaDelPortal.Derivar(Con(ClaveA), null!));
    }
}
