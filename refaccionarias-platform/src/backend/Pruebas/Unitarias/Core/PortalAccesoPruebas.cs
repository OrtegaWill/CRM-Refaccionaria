using System.Security.Cryptography;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Dominio.Portal;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>IT-586 (SPEC-SYN-003 §8.1, §8.3 y §8.4): TOTP con los vectores de RFC 6238, un solo uso, cifrado del secreto, contraseña del portal y espera creciente.</summary>
public sealed class PortalAccesoPruebas
{
    private static readonly byte[] SemillaRfc = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory]
    [InlineData(59L, "94287082")]
    [InlineData(1111111109L, "07081804")]
    [InlineData(1111111111L, "14050471")]
    [InlineData(1234567890L, "89005924")]
    [InlineData(2000000000L, "69279037")]
    [InlineData(20000000000L, "65353130")]
    public void IT586_totp_cumple_los_vectores_de_RFC_6238_con_SHA1(long segundos, string esperado) =>
        Assert.Equal(esperado, Totp.Calcular(SemillaRfc, segundos / 30, 8));

    [Fact]
    public void CP_SYN_82_un_codigo_TOTP_ya_usado_o_de_un_paso_anterior_se_rechaza()
    {
        var ahora = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var paso = Totp.PasoDe(ahora);
        var codigo = Totp.Calcular(SemillaRfc, paso);
        Assert.Equal(paso, Totp.Verificar(SemillaRfc, codigo, ahora, null));
        Assert.Null(Totp.Verificar(SemillaRfc, codigo, ahora, paso));
        Assert.Null(Totp.Verificar(SemillaRfc, Totp.Calcular(SemillaRfc, paso - 1), ahora, paso));
        Assert.Equal(paso + 1, Totp.Verificar(SemillaRfc, Totp.Calcular(SemillaRfc, paso + 1), ahora, paso));
        Assert.Null(Totp.Verificar(SemillaRfc, Totp.Calcular(SemillaRfc, paso + 2), ahora, null));
        Assert.Null(Totp.Verificar(SemillaRfc, "12345", ahora, null));
        Assert.Null(Totp.Verificar(SemillaRfc, "abcdef", ahora, null));
    }

    [Fact]
    public void IT586_base32_y_enlace_de_la_aplicacion_de_codigos()
    {
        Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", Base32.Codificar(SemillaRfc));
        Assert.Equal(SemillaRfc, Base32.Decodificar("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ"));
        Assert.StartsWith("otpauth://totp/Portal:ana%40ficticia.invalid?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&issuer=Portal", Totp.Enlace("Portal", "ana@ficticia.invalid", SemillaRfc), StringComparison.Ordinal);
    }

    [Fact]
    public void IT586_el_secreto_se_cifra_con_la_llave_y_no_se_abre_con_otra_ni_con_otro_dato_asociado()
    {
        var llave = RandomNumberGenerator.GetBytes(32);
        var asociado = Guid.CreateVersion7().ToByteArray();
        var cifrado = CifradoDeSecretos.Cifrar(llave, SemillaRfc, asociado);
        Assert.DoesNotContain(Encoding.ASCII.GetString(cifrado), "1234567890", StringComparison.Ordinal);
        Assert.Equal(SemillaRfc, CifradoDeSecretos.Descifrar(llave, cifrado, asociado));
        Assert.ThrowsAny<CryptographicException>(() => CifradoDeSecretos.Descifrar(RandomNumberGenerator.GetBytes(32), cifrado, asociado));
        Assert.ThrowsAny<CryptographicException>(() => CifradoDeSecretos.Descifrar(llave, cifrado, Guid.CreateVersion7().ToByteArray()));
    }

    [Fact]
    public void IT586_contrasena_del_portal_larga_sin_comunes_y_derivada_con_clave_adicional()
    {
        var errores = new List<DetalleError>();
        ContrasenaDelPortal.Validar("contrasena", "corta", "ana@ficticia.invalid", 12, errores);
        Assert.Equal(ContrasenaDelPortal.ReglaLargo, Assert.Single(errores).Mensaje);
        errores.Clear();
        ContrasenaDelPortal.Validar("contrasena", "sin mayúsculas ni signos obligatorios", "ana@ficticia.invalid", 12, errores);
        Assert.Empty(errores);
        ContrasenaDelPortal.Validar("contrasena", "ana-y-su-contraseña-larga", "ana@ficticia.invalid", 12, errores);
        Assert.Contains(errores, e => e.Mensaje == ContrasenaDelPortal.ReglaContieneCorreo);

        var clave = RandomNumberGenerator.GetBytes(32);
        var guardado = ContrasenaDelPortal.Derivar("frase de prueba bastante larga", clave, 1000);
        Assert.True(ContrasenaDelPortal.Verificar("frase de prueba bastante larga", clave, guardado));
        Assert.False(ContrasenaDelPortal.Verificar("frase de prueba bastante larga", RandomNumberGenerator.GetBytes(32), guardado));
        Assert.False(ContrasenaDelPortal.Verificar("otra frase de prueba larga", clave, guardado));
        Assert.False(ContrasenaDelPortal.VerificarContraNadie("frase de prueba bastante larga", clave, 1000));
    }

    [Fact]
    public void IT586_espera_creciente_con_tope_y_sin_espera_bajo_el_umbral()
    {
        var basica = TimeSpan.FromSeconds(2);
        var tope = TimeSpan.FromMinutes(15);
        Assert.Equal(TimeSpan.Zero, EsperaCreciente.Calcular(4, 5, basica, tope));
        Assert.Equal(TimeSpan.FromSeconds(2), EsperaCreciente.Calcular(5, 5, basica, tope));
        Assert.Equal(TimeSpan.FromSeconds(8), EsperaCreciente.Calcular(7, 5, basica, tope));
        Assert.Equal(tope, EsperaCreciente.Calcular(500, 5, basica, tope));
    }

    [Fact]
    public void IT586_codigos_de_recuperacion_diez_distintos_y_normalizados()
    {
        var codigos = CodigosDeRecuperacion.Generar();
        Assert.Equal(10, codigos.Distinct().Count());
        Assert.All(codigos, c => Assert.Matches("^[A-Z2-7]{5}-[A-Z2-7]{5}$", c));
        var llave = RandomNumberGenerator.GetBytes(32);
        Assert.Equal(ResumenDeRecuperacion.Calcular(llave, codigos[0]), ResumenDeRecuperacion.Calcular(llave, codigos[0].Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant()));
    }

    [Fact]
    public void IT606_el_resumen_de_un_codigo_de_recuperacion_es_un_HMAC_que_depende_de_la_llave()
    {
        var llave = RandomNumberGenerator.GetBytes(32);
        const string codigo = "ABCDE-FGH23";
        Assert.Equal(HMACSHA256.HashData(llave, Encoding.UTF8.GetBytes("ABCDEFGH23")), ResumenDeRecuperacion.Calcular(llave, codigo));
        Assert.NotEqual(ResumenDeRecuperacion.Calcular(llave, codigo), ResumenDeRecuperacion.Calcular(RandomNumberGenerator.GetBytes(32), codigo));
        Assert.NotEqual(SHA256.HashData(Encoding.UTF8.GetBytes("ABCDEFGH23")), ResumenDeRecuperacion.Calcular(llave, codigo));
    }

    [Theory]
    [InlineData(32, 32, true)]
    [InlineData(32, 48, true)]
    [InlineData(0, 32, false)]
    [InlineData(32, 0, false)]
    [InlineData(31, 32, false)]
    [InlineData(32, 16, false)]
    public void IT606_las_llaves_del_portal_se_validan_por_largo(int llave, int clave, bool validas)
    {
        var opciones = new OpcionesDelPortal
        {
            LlaveDeSecretos = llave == 0 ? null : Convert.ToBase64String(RandomNumberGenerator.GetBytes(llave)),
            ClaveAdicional = clave == 0 ? null : Convert.ToBase64String(RandomNumberGenerator.GetBytes(clave)),
        };
        Assert.Equal(validas, opciones.LlavesValidas());
        Assert.False(new OpcionesDelPortal { LlaveDeSecretos = "no es base64", ClaveAdicional = "tampoco" }.LlavesValidas());
    }
}
