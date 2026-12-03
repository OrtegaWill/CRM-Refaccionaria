using System.Diagnostics;
using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Validacion;
using Plataforma.Fiscal.Dominio.Xml;
using Xunit;
using Xunit.Abstractions;
using static Plataforma.Pruebas.Unitarias.Fiscal.DatosDePrueba;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>IT-063, revisión ciclo 1 (SPEC-FIS-001 §6.1 puntos 9 y 10): textos hostiles y XML contra el esquema oficial incrustado.</summary>
public sealed class TextosYEsquemaPruebas(ITestOutputHelper salida)
{
    private const string Numero = "30001000000500003416";

    private static ResultadoDeArmado Armar(EncabezadoDeComprobante e) => ArmadorDeIngreso.Armar(e, [Linea(1m, 100m, 0m, Tasa(Iva, 16m, 16m))], 116m, false, 2);

    private static EncabezadoDeComprobante ConNombres(string emisor, string receptor)
    {
        var e = Encabezado();
        return e with { Emisor = e.Emisor with { Nombre = emisor }, Receptor = e.Receptor with { Nombre = receptor } };
    }

    [Theory]
    [InlineData("UNO|DOS\u0001 SA", "UNODOS SA")]
    [InlineData("A\u0000B\u001F\t\r\n C", "AB C")]
    [InlineData("X\uFFFEY\uFFFF", "XY")]
    public void BR_FIS_001_los_nombres_de_emisor_y_receptor_se_limpian_y_el_xml_se_arma(string hostil, string limpio)
    {
        var r = Armar(ConNombres(hostil, hostil));

        Assert.Null(r.Error);
        Assert.Equal((limpio, limpio), (r.Comprobante!.Encabezado.Emisor.Nombre, r.Comprobante.Encabezado.Receptor.Nombre));
        Assert.Empty(ValidadorDeComprobante.Validar(r.Comprobante, 116m));
    }

    [Fact]
    public void BR_FIS_001_un_sustituto_suelto_se_quita_y_un_par_completo_se_conserva()
    {
        // En InlineData un sustituto suelto no llega intacto: se construye aquí.
        var alto = new string((char)0xD800, 1);
        var bajo = new string((char)0xDC00, 1);
        var par = char.ConvertFromUtf32(0x20000);

        foreach (var (hostil, limpio) in new[] { ("A" + alto + "B", "AB"), ("A" + bajo, "A"), (bajo + alto + "Z", "Z"), ("A" + alto + par, "A" + par) })
        {
            Assert.Equal(limpio, TextoFiscal.Limpiar(hostil, 300, out _));
            var r = Armar(ConNombres(hostil, hostil));
            Assert.Null(r.Error);
            Assert.Empty(ValidadorDeComprobante.Validar(r.Comprobante!, 116m));
        }
    }

    public static IEnumerable<object[]> NombresQueSonError() => [[new string('N', 301)], [new string('N', 400)], ["|\u0001|"], ["   "], [string.Empty]];

    [Theory]
    [MemberData(nameof(NombresQueSonError))]
    public void BR_FIS_001_un_nombre_vacio_o_demasiado_largo_es_un_error_con_codigo_sin_recorte(string nombre)
    {
        var e = Encabezado();
        foreach (var encabezado in new[] { ConNombres(nombre, "PUBLICO"), ConNombres("EMISOR", nombre) })
        {
            Assert.Equal("fis.texto.no_valido", Armar(encabezado).Error?.Codigo);
            Assert.Equal("fis.texto.no_valido", ArmadorDeEgreso.Armar(encabezado with { Tipo = "E" }, [Devuelta(1m, 116m, Tasa(Iva, 16m, 0m))], 116m, 2).Error?.Codigo);
            var global = ArmadorDeGlobal.Armar(encabezado with { InformacionGlobal = new InformacionGlobal("01", "12", "2026") }, []);
            Assert.Equal("fis.texto.no_valido", global.Error?.Codigo);
        }

        Assert.Equal(300, Armar(e with { Emisor = e.Emisor with { Nombre = new string('N', 300) } }).Comprobante!.Encabezado.Emisor.Nombre.Length);
    }

    [Theory]
    [InlineData("64\u0001000")]
    [InlineData("64|000")]
    [InlineData("64\uFFFE000")]
    public void BR_FIS_001_una_clave_con_caracteres_no_admitidos_no_se_corrige_es_un_error(string hostil)
    {
        var linea = Linea(1m, 100m, 0m, Tasa(Iva, 16m, 16m));

        Assert.Equal("fis.texto.no_valido", Armar(Encabezado() with { LugarExpedicion = hostil }).Error?.Codigo);
        Assert.Equal("fis.texto.no_valido", ArmadorDeIngreso.Armar(Encabezado(), [linea with { ClaveProdServ = hostil }], 116m, false, 2).Error?.Codigo);
        Assert.Equal("fis.texto.no_valido", ArmadorDeIngreso.Armar(Encabezado(), [linea with { Impuestos = [Tasa(hostil, 16m, 16m)] }], 116m, false, 2).Error?.Codigo);
        var global = ArmadorDeGlobal.Armar(Encabezado(global: new InformacionGlobal("01", "12", "2026")), [new VentaParaGlobal("F-1", 100m, 16m, 116m, [new GrupoDeVenta(hostil, "Tasa", 16m, 100m, 16m)])]);
        Assert.Equal("F-1", Assert.Single(global.Excluidas).Folio);
    }

    [Fact]
    public void BR_FIS_001_un_comprobante_hecho_a_mano_con_un_texto_sin_limpiar_no_truena_ni_se_sella()
    {
        var c = XmlYSelloPruebas.Ingreso();
        using var certificado = XmlYSelloPruebas.Certificado();
        foreach (var nombre in new[] { "A\u0001B", "A|B", new string('N', 400) })
        {
            var malo = c with { Encabezado = c.Encabezado with { Receptor = c.Encabezado.Receptor with { Nombre = nombre } } };

            var r = Sellador.Sellar(malo, certificado);

            Assert.Null(r.Sellado);
            Assert.All(r.Errores, e => Assert.Equal("fis.texto.no_valido", e.Codigo));
            Assert.NotEmpty(ValidadorDeComprobante.Validar(malo, 1050.78m));
        }
    }

    public static IEnumerable<object[]> FueraDelEsquema() => [["rfc"], ["claveProdServ"], ["regimen"], ["codigoPostal"], ["uuid"]];

    private static Comprobante Alterado(string que)
    {
        var c = XmlYSelloPruebas.Ingreso();
        var e = c.Encabezado;
        return que switch
        {
            "rfc" => c with { Encabezado = e with { Receptor = e.Receptor with { Rfc = "NO-ES-RFC" } } },
            "claveProdServ" => c with { Conceptos = [c.Conceptos[0] with { ClaveProdServ = "99999999" }, .. c.Conceptos.Skip(1)] },
            "regimen" => c with { Encabezado = e with { Emisor = e.Emisor with { RegimenFiscal = "999" } } },
            "codigoPostal" => c with { Encabezado = e with { LugarExpedicion = "ABCDE" } },
            _ => c with { Encabezado = e with { Relacionados = new Relacionados("01", ["no-es-un-folio-fiscal"]) } },
        };
    }

    [Theory]
    [MemberData(nameof(FueraDelEsquema))]
    public void S2_un_xml_que_no_cumple_el_esquema_no_pasa_el_validador_ni_se_sella(string que)
    {
        var malo = Alterado(que);
        using var certificado = XmlYSelloPruebas.Certificado();

        var errores = ValidadorDeComprobante.Validar(malo, 1050.78m);
        var sellado = Sellador.Sellar(malo, certificado);

        Assert.Empty(ValidadorDeComprobante.ValidarCuentas(malo, 1050.78m));
        Assert.NotEmpty(errores);
        Assert.All(errores, e => Assert.Equal("fis.xml.no_cumple_esquema", e.Codigo));
        Assert.Null(sellado.Sellado);
        Assert.Contains(sellado.Errores, e => e.Codigo == "fis.xml.no_cumple_esquema");
    }

    [Theory]
    [InlineData("<a/>")]
    [InlineData("esto no es XML")]
    [InlineData("<!DOCTYPE x [<!ENTITY e SYSTEM \"http://example.com/e\">]><x>&e;</x>")]
    public void S2_un_texto_que_no_es_un_cfdi_es_un_error_con_codigo(string xml)
    {
        var errores = ValidadorDeEsquema.Validar(xml);

        Assert.NotEmpty(errores);
        Assert.All(errores, e => Assert.Equal("fis.xml.no_cumple_esquema", e.Codigo));
    }

    [Fact]
    public void S2_un_certificado_cuyo_numero_no_son_20_digitos_no_sella()
    {
        using var certificado = XmlYSelloPruebas.Certificado("ABC\u0001");

        var r = Sellador.Sellar(XmlYSelloPruebas.Ingreso(), certificado);

        Assert.Null(r.Sellado);
        Assert.Equal("fis.xml.no_cumple_esquema", Assert.Single(r.Errores).Codigo);
    }

    [Fact]
    public void S2_el_conjunto_de_esquemas_se_compila_una_vez_y_se_mide_el_costo_de_validar()
    {
        var reloj = Stopwatch.StartNew();
        var primero = ValidadorDeEsquema.Esquemas;
        var compilar = reloj.Elapsed;
        var xml = ConstructorDeXml.Construir(XmlYSelloPruebas.Ingreso(), Numero, "AA==", "AA==");
        reloj.Restart();
        for (var n = 0; n < 200; n++)
        {
            Assert.Empty(ValidadorDeEsquema.Validar(xml));
        }

        var porXml = reloj.Elapsed.TotalMilliseconds / 200;
        var linea = Linea(1m, 100m, 0m, Tasa(Iva, 16m, 16m)) with { ClaveProdServ = "95141904" };
        var grande = ArmadorDeIngreso.Armar(Encabezado(), [.. Enumerable.Repeat(linea, 500)], 58_000m, false, 2).Comprobante!;
        reloj.Restart();
        Assert.Empty(ValidadorDeEsquema.Validar(grande));

        Assert.Same(primero, ValidadorDeEsquema.Esquemas);
        salida.WriteLine($"compilar (si nadie lo había hecho) {compilar.TotalMilliseconds:F0} ms; XML de 3 conceptos {porXml:F2} ms; de 500 conceptos {reloj.Elapsed.TotalMilliseconds:F0} ms");
    }
}
