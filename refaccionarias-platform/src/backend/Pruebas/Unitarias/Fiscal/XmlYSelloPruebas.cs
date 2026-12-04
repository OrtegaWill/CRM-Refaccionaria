using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using System.Xml.Schema;
using System.Xml.Xsl;
using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Xml;
using Xunit;
using static Plataforma.Pruebas.Unitarias.Fiscal.DatosDePrueba;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// IT-063 (SPEC-FIS-001 §6.1 puntos 2, 14 y 18; T10): el XML contra el esquema oficial del SAT, la cadena original contra la hoja de transformación oficial, y el sello verificado con un
/// certificado generado aquí mismo. Todo sin red: el esquema y la hoja son los guardados en <c>Fiscal/Sat</c>.
/// </summary>
public sealed class XmlYSelloPruebas
{
    private const string Cuerpo = "http://www.sat.gob.mx/sitio_internet/cfd/4/cfdv40.xsd";

    internal static Comprobante Ingreso()
    {
        var lineas = new[]
        {
            Linea(2m, 233.982m, 25.998m, Tasa(Iva, 16m, 37.43712m)),
            Linea(3.25m, 648.57m, 0m, Tasa(Ieps, 8m, 51.8856m)),
            Linea(1m, 78.91m, 0m, Exento()),
        };
        return ArmadorDeIngreso.Armar(Encabezado(), lineas, 1050.78m, preciosConImpuesto: false, topeDeCentavos: 2).Comprobante!;
    }

    internal static Comprobante Egreso() =>
        ArmadorDeEgreso.Armar(
            Encabezado("E", new Relacionados("01", ["12345678-1234-4234-8234-123456789012"])), [Devuelta(1m, 1.03m, Tasa(Iva, 16m, 0m))], 1.03m, 2).Comprobante!;

    internal static Comprobante Global()
    {
        var ventas = new[]
        {
            new VentaParaGlobal("F-1", 100m, 16m, 116m, [new GrupoDeVenta(Iva, "Tasa", 16m, 100m, 16m)]),
            new VentaParaGlobal("F-2", 200m, 16m, 216m, [new GrupoDeVenta(Iva, "Tasa", 8m, 200m, 16m)]),
        };
        var r = ArmadorDeGlobal.Armar(Encabezado(global: new InformacionGlobal("01", "12", "2026")), ventas);
        Assert.Null(r.Error);
        return r.Comprobante!;
    }

    public static IEnumerable<object[]> Comprobantes() => [[nameof(Ingreso)], [nameof(Egreso)], [nameof(Global)]];

    private static Comprobante De(string nombre) => nombre switch { nameof(Ingreso) => Ingreso(), nameof(Egreso) => Egreso(), _ => Global() };

    private static ComprobanteSellado Sellado(Comprobante comprobante, X509Certificate2 certificado)
    {
        var r = Sellador.Sellar(comprobante, certificado);
        Assert.Empty(r.Errores);
        return r.Sellado!;
    }

    // El número de serie 30001000000500003416 y el RFC EKU9003173C9 son datos de prueba que publica el SAT; la fuente no se leyó en esta iteración. El certificado y su llave se generan aquí.
    internal static X509Certificate2 Certificado(string numeroDeSerie = "30001000000500003416")
    {
        using var rsa = RSA.Create(2048);
        var nombre = new X500DistinguishedName("CN=ESCUELA KEMPER URGATE, O=ESCUELA KEMPER URGATE, OID.2.5.4.45=EKU9003173C9");
        var peticion = new CertificateRequest(nombre, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var serie = Encoding.ASCII.GetBytes(numeroDeSerie);
        var publico = peticion.Create(nombre, X509SignatureGenerator.CreateForRSA(rsa, RSASignaturePadding.Pkcs1), DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(2), serie);
        return publico.CopyWithPrivateKey(rsa);
    }

    private static void ValidarContraElEsquema(string xml, ResolvedorDelSat resolvedor)
    {
        var conjunto = new XmlSchemaSet { XmlResolver = resolvedor };
        var ajustes = new XmlReaderSettings { XmlResolver = resolvedor, DtdProcessing = DtdProcessing.Prohibit };
        using (var lector = XmlReader.Create(ResolvedorDelSat.Direccion("sitio_internet/cfd/4/cfdv40.xsd").AbsoluteUri, ajustes))
        {
            conjunto.Add("http://www.sat.gob.mx/cfd/4", lector);
        }

        conjunto.Compile();
        var errores = new List<string>();
        var validacion = new XmlReaderSettings { ValidationType = ValidationType.Schema, Schemas = conjunto, XmlResolver = null };
        validacion.ValidationEventHandler += (_, e) => errores.Add(e.Message);
        using var documento = XmlReader.Create(new StringReader(xml), validacion);
        while (documento.Read())
        {
        }

        Assert.Empty(errores);
    }

    /// <summary>Corre la hoja oficial <c>cadenaoriginal_4_0.xslt</c> (con todas sus inclusiones guardadas) sobre el XML.</summary>
    private static string CadenaConLaHojaOficial(string xml, ResolvedorDelSat resolvedor)
    {
        var transformacion = new XslCompiledTransform();
        var ajustes = new XmlReaderSettings { XmlResolver = resolvedor, DtdProcessing = DtdProcessing.Parse };
        using (var hoja = XmlReader.Create(ResolvedorDelSat.Direccion("sitio_internet/cfd/4/cadenaoriginal_4_0/cadenaoriginal_4_0.xslt").AbsoluteUri, ajustes))
        {
            transformacion.Load(hoja, XsltSettings.Default, resolvedor);
        }

        using var entrada = XmlReader.Create(new StringReader(xml));
        using var salida = new StringWriter();
        transformacion.Transform(entrada, null, salida);
        return salida.ToString();
    }

    [Theory]
    [MemberData(nameof(Comprobantes))]
    public void S2_el_xml_armado_valida_contra_el_esquema_oficial_del_sat_sin_red(string nombre)
    {
        var resolvedor = new ResolvedorDelSat();
        using var certificado = Certificado();
        var xml = Sellado(De(nombre), certificado).Xml;

        ValidarContraElEsquema(xml, resolvedor);

        Assert.All(resolvedor.Pedidas, u => Assert.Equal("www.sat.gob.mx", u.Host));
        Assert.Contains(resolvedor.Pedidas, u => u.AbsoluteUri.EndsWith("catCFDI.xsd", StringComparison.Ordinal));
    }

    [Fact]
    public void S2_un_importe_con_menos_decimales_de_los_escritos_no_es_el_xml_del_armado()
    {
        var xml = ConstructorDeXml.Construir(Ingreso(), "30001000000500003416", string.Empty, null);

        Assert.Contains("ValorUnitario=\"199.558461\"", xml, StringComparison.Ordinal);
        Assert.Contains("Importe=\"648.564999\"", xml, StringComparison.Ordinal);
        Assert.Contains("Importe=\"51.885200\"", xml, StringComparison.Ordinal);
        Assert.Contains("SubTotal=\"987.45\"", xml, StringComparison.Ordinal);
        Assert.Contains("Total=\"1050.78\"", xml, StringComparison.Ordinal);
    }

    [Fact]
    public void BR_FIS_001_la_global_escribe_dos_decimales_en_valor_unitario_importe_base_e_impuesto()
    {
        var xml = ConstructorDeXml.Construir(Global(), "30001000000500003416", string.Empty, null);

        Assert.Contains("ValorUnitario=\"100.00\"", xml, StringComparison.Ordinal);
        Assert.Contains("Cantidad=\"1.000000\"", xml, StringComparison.Ordinal);
        Assert.Contains("<cfdi:Traslado Base=\"100.00\" Impuesto=\"002\" TipoFactor=\"Tasa\" TasaOCuota=\"0.160000\" Importe=\"16.00\"", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("100.000000", xml, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Comprobantes))]
    public void T10_la_cadena_escrita_en_codigo_es_la_de_la_hoja_oficial_del_sat_sin_red(string nombre)
    {
        var comprobante = De(nombre);
        var resolvedor = new ResolvedorDelSat();
        var xml = ConstructorDeXml.Construir(comprobante, "30001000000500003416", string.Empty, null);

        var oficial = CadenaConLaHojaOficial(xml, resolvedor);

        Assert.StartsWith("||4.0|", oficial, StringComparison.Ordinal);
        Assert.EndsWith("||", oficial, StringComparison.Ordinal);
        Assert.Equal(oficial, CadenaOriginal.De(comprobante, "30001000000500003416"));
    }

    [Theory]
    [MemberData(nameof(Comprobantes))]
    public void S1_el_sello_se_verifica_con_el_certificado_sobre_la_cadena_de_la_hoja_oficial(string nombre)
    {
        using var certificado = Certificado();
        var sellado = Sellado(De(nombre), certificado);
        var resolvedor = new ResolvedorDelSat();

        var cadenaOficial = CadenaConLaHojaOficial(sellado.Xml, resolvedor);

        Assert.Equal("30001000000500003416", sellado.NoCertificado);
        Assert.Equal(cadenaOficial, sellado.CadenaOriginal);
        Assert.True(Sellador.Verificar(cadenaOficial, sellado.Sello, certificado));
        ValidarContraElEsquema(sellado.Xml, resolvedor);
        Assert.Contains($"Sello=\"{sellado.Sello}\"", sellado.Xml, StringComparison.Ordinal);
        Assert.Contains($"Certificado=\"{Convert.ToBase64String(certificado.RawData)}\"", sellado.Xml, StringComparison.Ordinal);
    }

    [Fact]
    public void S1_cambiar_el_total_despues_de_sellar_hace_fallar_la_verificacion()
    {
        using var certificado = Certificado();
        var sellado = Sellado(Ingreso(), certificado);
        var alterado = sellado.Xml.Replace("Total=\"1050.78\"", "Total=\"1050.79\"", StringComparison.Ordinal);

        var cadena = CadenaConLaHojaOficial(alterado, new ResolvedorDelSat());

        Assert.NotEqual(sellado.CadenaOriginal, cadena);
        Assert.False(Sellador.Verificar(cadena, sellado.Sello, certificado));
    }

    [Fact]
    public void S1_otro_certificado_no_verifica_el_sello()
    {
        using var certificado = Certificado();
        using var otro = Certificado();
        var sellado = Sellado(Ingreso(), certificado);

        Assert.False(Sellador.Verificar(sellado.CadenaOriginal, sellado.Sello, otro));
    }

    [Fact]
    public void T10_el_resolvedor_falla_con_cualquier_direccion_que_no_sea_del_sat_y_con_un_archivo_que_falte()
    {
        var resolvedor = new ResolvedorDelSat();

        Assert.Throws<InvalidOperationException>(() => resolvedor.GetEntity(new Uri("http://example.com/x.xsd"), null, null));
        Assert.Throws<FileNotFoundException>(() => resolvedor.GetEntity(ResolvedorDelSat.Direccion("sitio_internet/cfd/no_existe.xsd"), null, null));
        Assert.Equal(Cuerpo, ResolvedorDelSat.Direccion("sitio_internet/cfd/4/cfdv40.xsd").AbsoluteUri);
    }
}
