using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Extensions.Configuration;
using Plataforma.Fiscal.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.FiscalConfiguracion;

/// <summary>SPEC-FIS-001 §6.1 punto 14 (IT-064; CP-FIS-76, mutación 14). Certificados y llaves inventados y generados dentro de la prueba: ninguno vive en el repositorio.</summary>
public sealed class CertificadosYSecretosPruebas : IDisposable
{
    private const string Rfc = "AAA010101AAA";
    private const string Contrasena = "clave-inventada-1";
    private static readonly DateTimeOffset Ahora = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly string _carpeta = Directory.CreateTempSubdirectory("fis-llave").FullName;

    public void Dispose() => Directory.Delete(_carpeta, recursive: true);

    private static ProtectorDeSecretos Protector(string? ruta) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [ProtectorDeSecretos.ClaveDeConfiguracion] = ruta }).Build());

    private ProtectorDeSecretos ProtectorConLlave()
    {
        var ruta = Path.Combine(_carpeta, "datos-protegidos.clave");
        ProtectorDeSecretos.CrearArchivoDeLlave(ruta);
        return Protector(ruta);
    }

    private static (byte[] Cer, byte[] Key) Par(string rfc = Rfc, string serie = "30001000000500000001", DateTimeOffset? desde = null, DateTimeOffset? hasta = null)
    {
        using var rsa = RSA.Create(2048);
        var nombre = new X500DistinguishedNameBuilder();
        nombre.AddOrganizationName("EMPRESA INVENTADA");
        nombre.Add("2.5.4.45", rfc + " / XXXX000000XXXXXX00");
        var titular = nombre.Build();
        var peticion = new CertificateRequest(titular, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificado = peticion.Create(
            titular, X509SignatureGenerator.CreateForRSA(rsa, RSASignaturePadding.Pkcs1), desde ?? Ahora.AddYears(-1), hasta ?? Ahora.AddYears(3), Encoding.ASCII.GetBytes(serie));
        return (certificado.RawData, rsa.ExportEncryptedPkcs8PrivateKey(Contrasena, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 2000)));
    }

    private static string Codigo((byte[] Cer, byte[] Key) par, string contrasena = Contrasena, bool esDeSello = true, string rfc = Rfc) =>
        AnalizadorDeCertificado.Analizar(par.Cer, par.Key, contrasena, esDeSello, rfc, Ahora) is { EsCorrecto: false } r ? r.Error!.Codigo : "correcto";

    [Fact]
    public void Punto14_un_par_correcto_da_numero_rfc_vigencia_y_la_llave_que_sella()
    {
        var par = Par();

        var r = AnalizadorDeCertificado.Analizar(par.Cer, par.Key, Contrasena, true, Rfc, Ahora);

        Assert.True(r.EsCorrecto);
        Assert.Equal("30001000000500000001", r.Valor.Numero);
        Assert.Equal(Rfc, r.Valor.Rfc);
        Assert.Equal(Ahora.AddYears(3), r.Valor.VigenteHasta);
        using var rsa = RSA.Create();
        rsa.ImportPkcs8PrivateKey(r.Valor.LlavePkcs8, out _);
        using var certificado = X509CertificateLoader.LoadCertificate(par.Cer);
        using var publica = certificado.GetRSAPublicKey()!;
        var firma = rsa.SignData("cadena"u8.ToArray(), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        Assert.True(publica.VerifyData("cadena"u8.ToArray(), firma, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void Punto14_cada_rechazo_tiene_su_codigo()
    {
        var par = Par();

        Assert.Equal("fis.certificado.contrasena_incorrecta", Codigo(par, contrasena: "otra"));
        Assert.Equal("fis.certificado.no_corresponde", Codigo((par.Cer, Par().Key)));
        Assert.Equal("fis.certificado.de_otro_rfc", Codigo(par, rfc: "BBB010101BBB"));
        Assert.Equal("fis.certificado.vencido", Codigo(Par(hasta: Ahora.AddDays(-1))));
        Assert.Equal("fis.certificado.vencido", Codigo(Par(desde: Ahora.AddDays(1))));
        Assert.Equal("fis.certificado.no_es_de_sello", Codigo(par, esDeSello: false));
        Assert.Equal("core.datos_invalidos", Codigo(([1, 2, 3], par.Key)));
    }

    [Fact]
    public void Mutacion14_cada_cifrado_usa_otro_nonce_y_la_fila_no_abre_en_otra_empresa_otro_numero_ni_otro_tipo()
    {
        var protector = ProtectorConLlave();
        var empresa = Guid.NewGuid();
        var plano = RandomNumberGenerator.GetBytes(64);

        var uno = protector.Cifrar(plano, empresa, "30001000000500000001", TiposDeSecreto.LlaveDeSello)!;
        var dos = protector.Cifrar(plano, empresa, "30001000000500000001", TiposDeSecreto.LlaveDeSello)!;

        Assert.NotEqual(uno.Nonce, dos.Nonce);
        Assert.NotEqual(uno.Contenido, dos.Contenido);
        Assert.Equal(12, uno.Nonce.Length);
        Assert.Equal(plano, protector.Descifrar(uno, empresa, "30001000000500000001", TiposDeSecreto.LlaveDeSello));
        Assert.Null(protector.Descifrar(uno, Guid.NewGuid(), "30001000000500000001", TiposDeSecreto.LlaveDeSello));
        Assert.Null(protector.Descifrar(uno, empresa, "30001000000500000002", TiposDeSecreto.LlaveDeSello));
        Assert.Null(protector.Descifrar(uno, empresa, "30001000000500000001", TiposDeSecreto.CredencialDeProveedor));
    }

    [Fact]
    public void CP_FIS_76_sin_llave_maestra_o_con_permisos_abiertos_o_de_otro_tamano_no_hay_cifrado()
    {
        Assert.False(Protector(null).Disponible);
        Assert.False(Protector(Path.Combine(_carpeta, "no-existe")).Disponible);
        Assert.Null(Protector(null).Cifrar([1], Guid.NewGuid(), "x", TiposDeSecreto.LlaveDeSello));

        var corta = Path.Combine(_carpeta, "corta");
        File.WriteAllBytes(corta, new byte[16]);
        Restringir(corta);
        Assert.False(Protector(corta).Disponible);

        var ruta = Path.Combine(_carpeta, "abierta");
        ProtectorDeSecretos.CrearArchivoDeLlave(ruta);
        Assert.True(Protector(ruta).Disponible);
        Assert.Throws<IOException>(() => ProtectorDeSecretos.CrearArchivoDeLlave(ruta));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(ruta, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
            Assert.False(Protector(ruta).Disponible);
        }
    }

    [Fact]
    public void CP_FIS_76_el_archivo_dpapi_del_instalador_se_abre_en_sus_dos_capas_y_lo_que_no_tiene_esa_forma_no_da_llave()
    {
        var llave = RandomNumberGenerator.GetBytes(32);
        // Como Guardar-Protegido: Base64 de lo protegido, y lo protegido es la llave en Base64. La capa de DPAPI se sustituye por una inversión de bytes para probarlo en cualquier sistema.
        string Archivo(byte[] bytes) => Convert.ToBase64String([.. Encoding.UTF8.GetBytes(Convert.ToBase64String(bytes)).Reverse()]);
        static byte[] Abrir(byte[] protegido) => [.. protegido.Reverse()];

        Assert.Equal(llave, ProtectorDeSecretos.LlaveDeArchivoProtegido(Archivo(llave) + "\r\n", Abrir));
        Assert.Null(ProtectorDeSecretos.LlaveDeArchivoProtegido(Archivo(new byte[16]), Abrir));
        Assert.Null(ProtectorDeSecretos.LlaveDeArchivoProtegido("no es base64 ***", Abrir));
        Assert.Null(ProtectorDeSecretos.LlaveDeArchivoProtegido(Convert.ToBase64String(llave), Abrir));
        Assert.Null(ProtectorDeSecretos.LlaveDeArchivoProtegido(Archivo(llave), _ => throw new CryptographicException("de otro equipo")));
    }

    [Fact]
    public void CP_FIS_76_en_Windows_la_llave_protegida_con_DPAPI_del_equipo_cifra_y_descifra()
    {
        var ruta = Path.Combine(_carpeta, "datos-protegidos.clave.dpapi");
        if (!OperatingSystem.IsWindows())
        {
            // Fuera de Windows no hay DPAPI: un archivo .dpapi nunca se toma como llave en claro, aunque mida 32 bytes.
            File.WriteAllBytes(ruta, new byte[32]);
            Restringir(ruta);
            Assert.False(Protector(ruta).Disponible);
            return;
        }

        var enBase64 = Encoding.UTF8.GetBytes(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        File.WriteAllText(ruta, Convert.ToBase64String(ProtectedData.Protect(enBase64, null, DataProtectionScope.LocalMachine)));
        var protector = Protector(ruta);
        var empresa = Guid.NewGuid();

        var cifrado = protector.Cifrar([7, 8, 9], empresa, "x", TiposDeSecreto.LlaveDeSello)!;

        Assert.Equal([7, 8, 9], protector.Descifrar(cifrado, empresa, "x", TiposDeSecreto.LlaveDeSello));
        File.WriteAllText(ruta, "alterado");
        Assert.False(protector.Disponible);
    }

    private static void Restringir(string ruta)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(ruta, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Theory]
    [InlineData("AAA010101AAA", true, true)]
    [InlineData("AAAA010101AAA", true, false)]
    [InlineData("A&Ñ010101AA1", true, true)]
    [InlineData("AAA011301AAA", false, true)]
    [InlineData("AA010101AAA", false, false)]
    [InlineData("AAA010101AAB", false, true)]
    public void RFC_segun_el_patron_de_tdCFDI(string rfc, bool valido, bool moral)
    {
        Assert.Equal(valido, ReglasDeRfc.TieneFormato(rfc));
        if (valido)
        {
            Assert.Equal(moral, ReglasDeRfc.EsMoral(rfc));
        }
    }

    [Fact]
    public void Mutacion13_la_clave_propia_del_concepto_gana_a_la_de_su_categoria()
    {
        var propia = new ClaveConceptoDto("concepto", Guid.NewGuid(), null, "PROPIA", null, null, null, null, 1);
        var categoria = new ClaveConceptoDto("categoria", null, Guid.NewGuid(), "CATEGORIA", null, null, null, null, 1);

        Assert.Equal("PROPIA", AdministrarClaves.ClaveQueRige(propia, categoria));
        Assert.Equal("CATEGORIA", AdministrarClaves.ClaveQueRige(null, categoria));
        Assert.Null(AdministrarClaves.ClaveQueRige(null, null));
    }
}
