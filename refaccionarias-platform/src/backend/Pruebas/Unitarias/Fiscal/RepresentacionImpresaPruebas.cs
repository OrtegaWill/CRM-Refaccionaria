using System.Text;
using MigraDoc.DocumentObjectModel;
using PdfSharp.Pdf.IO;
using Plataforma.Fiscal.Aplicacion.Impresion;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 16 (US-FIS-002, iteración E): representación impresa del CFDI timbrado. Contenido mínimo de la regla 2.7.1.7 y del art. 29-A, marcas «CANCELADO» y
/// «SIN VALIDEZ FISCAL» en cada página y cadena original del timbre. Los textos esperados y el XML se escriben a mano (L4); RFC, nombres y sellos son ficticios.
/// </summary>
public sealed class RepresentacionImpresaPruebas
{
    private const string Uuid = "6F1E2D3C-4B5A-4978-8695-A4B3C2D1E0F9";
    private const string SelloCfd = "U0VMTE9ERUxFTUlTT1JGSUNUSUNJT1NFTExPREVMRU1JU09SRklDVElDSU8=";
    private const string SelloSat = "U0VMTE9ERUxTQVRGSUNUSUNJT1NFTExPREVMU0FURklDVElDSU8=";

    private static string Xml(int conceptos = 2, string leyenda = "") =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
        "<cfdi:Comprobante xmlns:cfdi=\"http://www.sat.gob.mx/cfd/4\" xmlns:tfd=\"http://www.sat.gob.mx/TimbreFiscalDigital\" Version=\"4.0\" Serie=\"F\" Folio=\"17\" " +
        "Fecha=\"2026-12-01T10:00:00\" Sello=\"" + SelloCfd + "\" FormaPago=\"01\" NoCertificado=\"30001000000500003416\" Certificado=\"MIIB\" SubTotal=\"200.00\" " +
        "Descuento=\"10.00\" Moneda=\"MXN\" Total=\"220.40\" TipoDeComprobante=\"I\" Exportacion=\"01\" MetodoPago=\"PUE\" LugarExpedicion=\"64000\">" +
        "<cfdi:CfdiRelacionados TipoRelacion=\"04\"><cfdi:CfdiRelacionado UUID=\"11111111-2222-4333-8444-555555555555\"/></cfdi:CfdiRelacionados>" +
        "<cfdi:Emisor Rfc=\"AAA010101AAA\" Nombre=\"EMISOR FICTICIO\" RegimenFiscal=\"601\"/>" +
        "<cfdi:Receptor Rfc=\"BBB010101BBA\" Nombre=\"RECEPTOR FICTICIO\" DomicilioFiscalReceptor=\"06000\" RegimenFiscalReceptor=\"601\" UsoCFDI=\"G01\"/>" +
        "<cfdi:Conceptos>" +
        string.Concat(Enumerable.Range(1, conceptos).Select(i =>
            $"<cfdi:Concepto ClaveProdServ=\"25174800\" NoIdentificacion=\"P-{i}\" Cantidad=\"1.5\" ClaveUnidad=\"H87\" Unidad=\"Pieza\" Descripcion=\"Parte ficticia {i}\" " +
            "ValorUnitario=\"66.666667\" Importe=\"100.00\" Descuento=\"5.00\" ObjetoImp=\"02\"/>")) +
        "</cfdi:Conceptos>" +
        "<cfdi:Impuestos TotalImpuestosTrasladados=\"30.40\"><cfdi:Traslados><cfdi:Traslado Base=\"190.00\" Impuesto=\"002\" TipoFactor=\"Tasa\" TasaOCuota=\"0.160000\" Importe=\"30.40\"/>" +
        "</cfdi:Traslados></cfdi:Impuestos>" +
        "<cfdi:Complemento><tfd:TimbreFiscalDigital Version=\"1.1\" UUID=\"" + Uuid + "\" FechaTimbrado=\"2026-12-01T10:00:05\" RfcProvCertif=\"CCC010101CCC\" " + leyenda +
        "SelloCFD=\"" + SelloCfd + "\" NoCertificadoSAT=\"00001000000700000001\" SelloSAT=\"" + SelloSat + "\"/></cfdi:Complemento>" +
        "</cfdi:Comprobante>";

    private static DatosDeImpresion Datos(string estado = "timbrado", string ambiente = "produccion", int conceptos = 2) =>
        new(CfdiImpreso.Leer(Encoding.UTF8.GetBytes(Xml(conceptos))), estado, ambiente, ["A-000123"]);

    [Fact]
    public void Punto16_lleva_el_contenido_minimo_de_la_regla_2_7_1_7_y_la_leyenda()
    {
        var textos = GeneradorDePdfDeComprobante.Textos(Datos());
        var todo = string.Join('\n', textos);
        string[] esperados =
        [
            "CFDI de Ingreso F-17", $"Folio fiscal: {Uuid}", "EMISOR FICTICIO", "RFC: AAA010101AAA", "Régimen fiscal: 601", "Lugar de expedición: 64000",
            "RECEPTOR FICTICIO", "RFC: BBB010101BBA", "Domicilio fiscal: 06000", "Uso del CFDI: G01",
            "Fecha y hora de emisión: 2026-12-01T10:00:00", "Fecha y hora de certificación: 2026-12-01T10:00:05",
            "No. de certificado del emisor: 30001000000500003416", "No. de certificado del SAT: 00001000000700000001",
            "Forma de pago: 01", "Método de pago: PUE", "Moneda: MXN", "Folio de la venta: A-000123",
            "CFDI relacionados (tipo de relación 04): 11111111-2222-4333-8444-555555555555",
            "Parte ficticia 1", "Parte ficticia 2", "25174800", "66.666667", "H87 Pieza",
            "Subtotal: 200.00 MXN", "Descuento: 10.00 MXN", "Impuesto trasladado 002 Tasa 0.160000: 30.40 MXN", "Total: 220.40 MXN",
            "Este documento es una representación impresa de un CFDI",
        ];
        foreach (var e in esperados)
        {
            Assert.Contains(e, todo, StringComparison.Ordinal);
        }

        Assert.Contains(SelloCfd, textos);
        Assert.Contains(SelloSat, textos);
        Assert.Contains($"||1.1|{Uuid}|2026-12-01T10:00:05|CCC010101CCC|{SelloCfd}|00001000000700000001||", textos);
        Assert.DoesNotContain("CANCELADO", todo, StringComparison.Ordinal);
        Assert.DoesNotContain("SIN VALIDEZ FISCAL", todo, StringComparison.Ordinal);
    }

    [Fact]
    public void Punto16_cadena_original_del_timbre_con_leyenda_y_espacios_normalizados()
    {
        var cfdi = CfdiImpreso.Leer(Encoding.UTF8.GetBytes(Xml(leyenda: "Leyenda=\"  Texto   de\tprueba \" ")));
        Assert.Equal($"||1.1|{Uuid}|2026-12-01T10:00:05|CCC010101CCC|Texto de prueba|{SelloCfd}|00001000000700000001||", cfdi.Timbre.CadenaOriginal);
    }

    [Theory]
    [InlineData("timbrado", "produccion", "")]
    [InlineData("cancelacionEnProceso", "produccion", "")]
    [InlineData("cancelado", "produccion", "CANCELADO")]
    [InlineData("timbrado", "pruebas", "SIN VALIDEZ FISCAL")]
    [InlineData("timbrado", "simulado", "SIN VALIDEZ FISCAL")]
    [InlineData("cancelado", "simulado", "CANCELADO|SIN VALIDEZ FISCAL")]
    public void Punto16_marcas_en_el_encabezado_de_cada_pagina(string estado, string ambiente, string esperadas)
    {
        var datos = Datos(estado, ambiente);
        var marcas = GeneradorDePdfDeComprobante.Marcas(datos);
        Assert.Equal(esperadas.Length == 0 ? [] : esperadas.Split('|'), marcas);

        // Van en el encabezado principal de la sección, que MigraDoc repite en cada página, y no hay otro distinto para la primera.
        var seccion = Assert.Single(GeneradorDePdfDeComprobante.Construir(datos).Sections.OfType<Section>());
        Assert.False(seccion.PageSetup.DifferentFirstPageHeaderFooter);
        Assert.Equal(marcas, seccion.Headers.Primary.Elements.OfType<Paragraph>().Select(p => string.Concat(p.Elements.OfType<Text>().Select(t => t.Content))));
    }

    [Fact(Timeout = 60_000)]
    public async Task Punto16_el_pdf_es_carta_y_un_comprobante_largo_ocupa_varias_paginas()
    {
        await Task.Yield();
        var pdf = GeneradorDePdfDeComprobante.Generar(Datos("timbrado", "pruebas", conceptos: 120));
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        using var flujo = new MemoryStream(pdf);
        using var leido = PdfReader.Open(flujo, PdfDocumentOpenMode.Import);
        Assert.True(leido.PageCount > 1, $"Páginas: {leido.PageCount}");
        Assert.All(leido.Pages.Cast<PdfSharp.Pdf.PdfPage>(), p => Assert.Equal(612, p.Width.Point, 0));
    }

    [Fact]
    public void Punto16_un_xml_sin_timbre_no_se_imprime()
    {
        var sinTimbre = Xml().Replace("<cfdi:Complemento>", "<cfdi:Complemento><x/>", StringComparison.Ordinal)
            .Replace("tfd:TimbreFiscalDigital", "tfd:Otro", StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => CfdiImpreso.Leer(Encoding.UTF8.GetBytes(sinTimbre)));
    }
}
