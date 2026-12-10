using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Sincronizacion;

/// <summary>IT-503 (SPEC-SYN-002 §8.5, CP-SYN-90): firma del índice con la clave del central y verificación en la sucursal. La clave se genera al correr.</summary>
public sealed class FirmaDeVersionesPruebas : IDisposable
{
    private readonly ECDsa _clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly string _archivo = Path.Combine(Path.GetTempPath(), "it503u-" + Guid.NewGuid().ToString("N") + ".pem");

    public FirmaDeVersionesPruebas() => File.WriteAllText(_archivo, _clave.ExportPkcs8PrivateKeyPem());

    public void Dispose()
    {
        _clave.Dispose();
        File.Delete(_archivo);
    }

    private static readonly byte[] Indice = Encoding.UTF8.GetBytes("{\"formato\":1,\"ambito\":\"empresa\",\"numero\":7}");

    private string? Firmar(byte[] datos) => new FirmanteDeArchivo(Options.Create(new OpcionesDeVersiones { ArchivoDeClaveDeFirma = _archivo })).Firmar(datos);

    private static bool Verificar(string publica, byte[] datos, string? firma) =>
        new VerificadorDeConfiguracion(Options.Create(new OpcionesDeVersiones { ClavePublicaDeFirma = publica })).Verificar(datos, firma);

    private string Publica => Convert.ToBase64String(_clave.ExportSubjectPublicKeyInfo());

    [Fact]
    public void IT503_U1_la_firma_del_central_se_verifica_con_su_publica()
    {
        var firma = Firmar(Indice);
        Assert.NotNull(firma);
        Assert.True(Verificar(Publica, Indice, firma));
    }

    [Fact]
    public void IT503_U2_un_byte_cambiado_otra_clave_o_sin_publica_no_verifican()
    {
        var firma = Firmar(Indice);
        var alterado = (byte[])Indice.Clone();
        alterado[^2] ^= 0x01;
        Assert.False(Verificar(Publica, alterado, firma));

        using var otra = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.False(Verificar(Convert.ToBase64String(otra.ExportSubjectPublicKeyInfo()), Indice, firma));
        Assert.False(Verificar(string.Empty, Indice, firma));
        Assert.False(Verificar("no-es-base64", Indice, firma));
        Assert.False(Verificar(Publica, Indice, null));
        Assert.False(Verificar(Publica, Indice, "AAAA"));
    }

    [Fact]
    public void IT503_U3_sin_archivo_de_clave_no_se_firma()
    {
        Assert.Null(new FirmanteDeArchivo(Options.Create(new OpcionesDeVersiones())).Firmar(Indice));
        Assert.Null(new FirmanteDeArchivo(Options.Create(new OpcionesDeVersiones { ArchivoDeClaveDeFirma = _archivo + ".no" })).Firmar(Indice));
    }

    [Fact]
    public void IT503_U4_el_indice_se_lee_de_vuelta_igual_y_un_texto_roto_da_nulo()
    {
        var indice = new IndiceDeVersion(1, Guid.CreateVersion7(), Guid.CreateVersion7(), "empresa", 3, "1.2.0", [new ParteDelIndice(1, "empresa", new string('a', 64), 10)]);
        var leido = IndiceDeVersion.Leer(indice.Serializar());
        Assert.NotNull(leido);
        Assert.Equal(indice.Serializar(), leido.Serializar());
        Assert.Null(IndiceDeVersion.Leer("{roto"));
    }
}
