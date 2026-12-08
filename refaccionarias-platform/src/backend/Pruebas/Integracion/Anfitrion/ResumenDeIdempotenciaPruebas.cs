using System.Security.Cryptography;
using System.Text;
using Plataforma.Anfitrion.Sucursal.Idempotencia;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>
/// IT-450 (DEC-252; SPEC-CORE-002 §6.3): el resumen del cuerpo con HMAC (versión 2) y el SHA-256 legado (versión 1). Puras: sin base ni anfitrión.
/// Los vectores se calculan aquí con <see cref="HMACSHA256"/> y <see cref="SHA256"/>, sin pasar por el código que se prueba.
/// </summary>
public sealed class ResumenDeIdempotenciaPruebas
{
    // Llave de prueba armada byte por byte (no tiene forma de llave real; L71).
    private static readonly byte[] Llave = [.. Enumerable.Range(1, 32).Select(i => (byte)(i * 7))];
    private static readonly Guid Usuario = Guid.Parse("00000000-0000-7000-8000-0000000000a1");
    private const string Ruta = "POST /api/v1/ven/documentos";
    private static readonly byte[] Cuerpo = Encoding.UTF8.GetBytes("{\"total\":200}");

    private static byte[] HmacEsperado(byte[] llave, Guid usuario, string ruta, string consulta, byte[] cuerpo)
    {
        var mensaje = new List<byte>();
        mensaje.AddRange(Encoding.UTF8.GetBytes("core.idempotencia.v2"));
        mensaje.Add(0);
        mensaje.AddRange(usuario.ToByteArray());
        mensaje.Add(0);
        mensaje.AddRange(Encoding.UTF8.GetBytes(ruta));
        mensaje.Add(0);
        mensaje.AddRange(Encoding.UTF8.GetBytes(consulta));
        mensaje.Add((byte)'\n');
        mensaje.AddRange(cuerpo);
        return HMACSHA256.HashData(llave, mensaje.ToArray());
    }

    [Fact]
    public void CP_450_1_el_hmac_coincide_con_el_calculo_independiente_y_no_es_el_sha256()
    {
        var hmac = ResumenDePeticion.Hmac(Llave, Usuario, Ruta, "?a=1", "application/json", Cuerpo);

        Assert.Equal(HmacEsperado(Llave, Usuario, Ruta, "?a=1", Cuerpo), hmac);
        Assert.NotEqual(SHA256.HashData([.. Encoding.UTF8.GetBytes("?a=1\n"), .. Cuerpo]), hmac);
        Assert.Equal(32, hmac.Length);
    }

    [Fact]
    public void CP_450_2_el_hmac_cambia_con_la_llave_el_usuario_la_ruta_la_consulta_y_el_cuerpo()
    {
        var base_ = ResumenDePeticion.Hmac(Llave, Usuario, Ruta, "", "application/json", Cuerpo);
        byte[] otraLlave = [.. Llave];
        otraLlave[0] ^= 1;

        Assert.NotEqual(base_, ResumenDePeticion.Hmac(otraLlave, Usuario, Ruta, "", "application/json", Cuerpo));
        Assert.NotEqual(base_, ResumenDePeticion.Hmac(Llave, Guid.Parse("00000000-0000-7000-8000-0000000000a2"), Ruta, "", "application/json", Cuerpo));
        Assert.NotEqual(base_, ResumenDePeticion.Hmac(Llave, Usuario, "POST /api/v1/tal/ordenes", "", "application/json", Cuerpo));
        Assert.NotEqual(base_, ResumenDePeticion.Hmac(Llave, Usuario, Ruta, "?x=1", "application/json", Cuerpo));
        Assert.NotEqual(base_, ResumenDePeticion.Hmac(Llave, Usuario, Ruta, "", "application/json", Encoding.UTF8.GetBytes("{\"total\":201}")));
        Assert.Equal(base_, ResumenDePeticion.Hmac(Llave, Usuario, Ruta, "", "application/json", Cuerpo));
        _ = Assert.Throws<ArgumentException>(() => ResumenDePeticion.Hmac(Llave.AsSpan(0, 16), Usuario, Ruta, "", null, Cuerpo));
    }

    [Fact]
    public void CP_450_2_en_multipart_el_separador_no_cuenta_y_el_resto_si()
    {
        static byte[] Multipart(string separador, string valor) =>
            Encoding.UTF8.GetBytes($"--{separador}\r\nContent-Disposition: form-data; name=\"a\"\r\n\r\n{valor}\r\n--{separador}--\r\n");

        var uno = ResumenDePeticion.Hmac(Llave, Usuario, Ruta, "", "multipart/form-data; boundary=AAAA1111", Multipart("AAAA1111", "x"));
        var otroSeparador = ResumenDePeticion.Hmac(Llave, Usuario, Ruta, "", "multipart/form-data; boundary=BBBB2222", Multipart("BBBB2222", "x"));
        var otroValor = ResumenDePeticion.Hmac(Llave, Usuario, Ruta, "", "multipart/form-data; boundary=BBBB2222", Multipart("BBBB2222", "y"));

        Assert.Equal(uno, otroSeparador);
        Assert.NotEqual(uno, otroValor);
    }

    [Fact]
    public void CP_450_2_la_comparacion_distingue_un_solo_bit_y_el_largo()
    {
        var a = ResumenDePeticion.Hmac(Llave, Usuario, Ruta, "", null, Cuerpo);
        byte[] b = [.. a];
        b[31] ^= 0x01;

        Assert.True(ResumenDePeticion.Coinciden(a, [.. a]));
        Assert.False(ResumenDePeticion.Coinciden(a, b));
        Assert.False(ResumenDePeticion.Coinciden(a, a.AsSpan(0, 31)));
    }

    [Fact]
    public void CP_450_3_el_legado_es_el_sha256_de_la_consulta_un_salto_y_el_cuerpo()
    {
        Assert.Equal(SHA256.HashData([.. Encoding.UTF8.GetBytes("?a=1\n"), .. Cuerpo]), ResumenDePeticion.Legado("?a=1", "application/json", Cuerpo));
        Assert.Equal(SHA256.HashData([.. Encoding.UTF8.GetBytes("\n"), .. Cuerpo]), ResumenDePeticion.Legado(null, null, Cuerpo));
        Assert.Equal(1, ResumenDePeticion.VersionLegada);
        Assert.Equal(2, ResumenDePeticion.VersionHmac);
    }
}
