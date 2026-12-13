using System.Text;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;
using Plataforma.Fiscal.Dominio.Xml;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Unitarias.Compartido;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 8 (IT-072): reglas puras de la cola. Esperas de reintento con ±20 % y sin límite; verificación de lo recibido antes de guardarlo como timbrado (mutación 6):
/// sin DTD, un solo timbre, folio fiscal válido y <b>nuestro</b> sello. Los valores esperados se escriben a mano (L4).
/// </summary>
public sealed class ColaFiscalPruebas
{
    private static readonly ReferenciaDeEnvio Referencia = new("00112233445566778899aabbccddeeff");

    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(3, 120)]
    [InlineData(4, 300)]
    [InlineData(5, 900)]
    [InlineData(6, 1800)]
    [InlineData(7, 1800)]
    [InlineData(250, 1800)]
    public void Punto8_las_esperas_siguen_la_tabla_y_despues_cada_30_minutos(int fallos, int segundos) =>
        Assert.Equal(TimeSpan.FromSeconds(segundos), EsperasDeLaCola.Siguiente(fallos, 0));

    [Fact]
    public void Punto8_el_azar_mueve_la_espera_a_lo_mas_20_por_ciento() =>
        Assert.Equal(
            [TimeSpan.FromSeconds(24), TimeSpan.FromSeconds(36), TimeSpan.FromMinutes(24), TimeSpan.FromMinutes(36), TimeSpan.FromSeconds(36)],
            [EsperasDeLaCola.Siguiente(1, -1), EsperasDeLaCola.Siguiente(1, 1), EsperasDeLaCola.Siguiente(9, -1), EsperasDeLaCola.Siguiente(9, 1), EsperasDeLaCola.Siguiente(1, 7)]);

    [Fact]
    public async Task Punto8_lo_timbrado_con_nuestro_sello_se_acepta_con_su_folio_fiscal()
    {
        var (xml, sello) = Sellado();
        var timbrado = await TimbrarAsync(xml);

        var timbre = VerificacionDeTimbrado.Verificar(timbrado, sello, out var motivo);

        Assert.NotNull(timbre);
        Assert.Equal(string.Empty, motivo);
        Assert.Equal(36, timbre.Uuid.Length);
        Assert.Contains(timbre.Uuid, Encoding.UTF8.GetString(timbrado), StringComparison.Ordinal);
        Assert.Equal(sello, VerificacionDeTimbrado.SelloDe(xml));
    }

    [Fact]
    public async Task IT592_si_sella_el_proveedor_se_acepta_el_timbre_sin_sello_nuestro_pero_no_algo_que_no_es_comprobante()
    {
        var (xml, _) = Sellado();
        var timbrado = await TimbrarAsync(xml);

        Assert.NotNull(VerificacionDeTimbrado.Verificar(timbrado, null, out _));
        Assert.Null(VerificacionDeTimbrado.Verificar("{\"id\":\"x\"}"u8, null, out _));
    }

    [Fact]
    public async Task Mutacion6_un_xml_timbrado_con_otro_sello_no_se_acepta()
    {
        var (_, nuestro) = Sellado();
        var (otroXml, _) = Sellado();
        var ajeno = await TimbrarAsync(otroXml);

        Assert.Null(VerificacionDeTimbrado.Verificar(ajeno, nuestro, out var motivo));
        Assert.Contains("sello", motivo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Punto8_dos_timbres_basura_o_dtd_no_se_aceptan()
    {
        var (xml, sello) = Sellado();
        var texto = Encoding.UTF8.GetString(await TimbrarAsync(xml));
        var inicio = texto.IndexOf("<tfd:TimbreFiscalDigital", StringComparison.Ordinal);
        var fin = texto.IndexOf("/>", inicio, StringComparison.Ordinal) + 2;
        var doble = texto.Insert(fin, texto[inicio..fin]);
        var conDtd = "<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]>" + texto[texto.IndexOf("<cfdi:Comprobante", StringComparison.Ordinal)..];

        Assert.Null(VerificacionDeTimbrado.Verificar(Encoding.UTF8.GetBytes(doble), sello, out var m1));
        Assert.Contains("exactamente un timbre", m1, StringComparison.Ordinal);
        Assert.Null(VerificacionDeTimbrado.Verificar("no es xml"u8, sello, out _));
        Assert.Null(VerificacionDeTimbrado.Verificar(Encoding.UTF8.GetBytes(conDtd), sello, out var m3));
        Assert.Contains("DTD", m3, StringComparison.Ordinal);
        Assert.Null(VerificacionDeTimbrado.Verificar(xml, sello, out var m4));
        Assert.Contains("timbre", m4, StringComparison.Ordinal);
    }

    // Revisión fiscal de IT-592: cuando sella el proveedor la cola coteja los datos del XML con lo guardado.
    [Theory]
    [InlineData("FX", "1001", "XAXX010101000", "2417.63", true)]
    [InlineData("FY", "1001", "XAXX010101000", "2417.63", false)]
    [InlineData("FX", "1002", "XAXX010101000", "2417.63", false)]
    [InlineData("FX", "1001", "XEXX010101000", "2417.63", false)]
    [InlineData("FX", "1001", "XAXX010101000", "2417.64", false)]
    public void IT592_sin_sello_nuestro_el_xml_debe_traer_serie_folio_receptor_y_total_del_comprobante(string serie, string folio, string rfc, string total, bool coincide)
    {
        var xml = Encoding.UTF8.GetBytes(
            "<cfdi:Comprobante xmlns:cfdi=\"http://www.sat.gob.mx/cfd/4\" Serie=\"" + serie + "\" Folio=\"" + folio + "\" Total=\"" + total + "\"><cfdi:Receptor Rfc=\"" + rfc + "\"/></cfdi:Comprobante>");

        Assert.Equal(coincide, VerificacionDeTimbrado.Coincide(xml, new ComprobanteBuscado("FX", "1001", "XAXX010101000", 2417.63m), out var motivo));
        Assert.Equal(coincide ? string.Empty : VerificacionDeTimbrado.MotivoOtroComprobante, motivo);
    }

    // DEC-245 (B5): con tolerancia de 1 centavo, los tres caminos que cotejan el total aceptan 1 y rechazan 2, hacia arriba y hacia abajo.
    [Theory]
    [InlineData("2417.63", true)]
    [InlineData("2417.64", true)]
    [InlineData("2417.62", true)]
    [InlineData("2417.65", false)]
    [InlineData("2417.61", false)]
    public void IT592_DEC245_el_total_admite_la_tolerancia_y_no_mas(string total, bool coincide)
    {
        var guardado = new ComprobanteBuscado("FX", "1001", "XAXX010101000", 2417.63m, 1);
        var xml = Encoding.UTF8.GetBytes(
            "<cfdi:Comprobante xmlns:cfdi=\"http://www.sat.gob.mx/cfd/4\" Serie=\"FX\" Folio=\"1001\" Total=\"" + total + "\"><cfdi:Receptor Rfc=\"XAXX010101000\"/><cfdi:Complemento>"
            + "<tfd:TimbreFiscalDigital xmlns:tfd=\"http://www.sat.gob.mx/TimbreFiscalDigital\" UUID=\"5A1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C4D\"/></cfdi:Complemento></cfdi:Comprobante>");
        var importe = decimal.Parse(total, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(coincide, VerificacionDeTimbrado.Coincide(xml, guardado, out _));
        Assert.Equal(coincide, AdaptadorDeCfdiExpress.VerificarXml(xml, guardado) is not null);
        Assert.Equal(coincide, ClasificadorDeRespuestas.EsNuestro(new RecursoDelProveedor("inv_1", "stamped", false, "FX", "1001", "XAXX010101000", importe, false, null, null, null, null, null, null), guardado));
        var busqueda = ConsultaAntesDeReenviar.Clasificar([new RenglonDeBusqueda("inv_1", "FX", "1001", "XAXX010101000", importe)], completa: true, guardado);
        Assert.Equal(coincide, busqueda is DesenlaceDeBusqueda.Una);
    }

    private static (byte[] Xml, string Sello) Sellado()
    {
        using var certificado = XmlYSelloPruebas.Certificado();
        var r = Sellador.Sellar(XmlYSelloPruebas.Ingreso(), certificado);
        Assert.Empty(r.Errores);
        return (Encoding.UTF8.GetBytes(r.Sellado!.Xml), r.Sellado.Sello);
    }

    private static async Task<byte[]> TimbrarAsync(byte[] xml)
    {
        var simulador = new ProveedorSimulado(new RelojFijo(new DateTimeOffset(2026, 12, 3, 18, 0, 0, TimeSpan.Zero)));
        var r = Assert.IsType<ResultadoDeTimbrado.Timbrado>(await simulador.TimbrarAsync(SolicitudDeTimbrado.Crear(Referencia, xml, "simulado"), CancellationToken.None));
        return r.Xml.ToArray();
    }
}
