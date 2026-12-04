using System.Text;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Xml;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 8, «Resolver porConfirmar sin timbrar dos veces» (CP-FIS-64): las reglas puras de la recuperación y la lectura del XML sellado con que se vuelve a armar. Plazos y
/// valores escritos aquí (L4).
/// </summary>
public sealed class RecuperacionDeLaColaPruebas
{
    private const string Zona = "America/Mexico_City";

    public static IEnumerable<object[]> Comprobantes() => [["ingreso"], ["egreso"], ["global"]];

    private static Comprobante De(string nombre) => nombre switch
    {
        "ingreso" => XmlYSelloPruebas.Ingreso(),
        "egreso" => XmlYSelloPruebas.Egreso(),
        _ => XmlYSelloPruebas.Global(),
    };

    [Theory]
    [MemberData(nameof(Comprobantes))]
    public void CP_FIS_64_leer_el_xml_sellado_y_escribirlo_otra_vez_da_los_mismos_bytes_y_la_misma_cadena(string nombre)
    {
        using var certificado = XmlYSelloPruebas.Certificado();
        var original = Sellador.Sellar(De(nombre), certificado).Sellado!;

        var leido = LectorDeComprobante.Leer(Encoding.UTF8.GetBytes(original.Xml));

        Assert.Equal(original.Xml, ConstructorDeXml.Construir(leido, original.NoCertificado, Convert.ToBase64String(certificado.RawData), original.Sello));
        Assert.Equal(original.CadenaOriginal, CadenaOriginal.De(leido, original.NoCertificado));
    }

    [Fact]
    public void CP_FIS_64_volver_a_armar_cambia_solo_la_fecha_y_el_sello_y_conserva_el_folio()
    {
        using var certificado = XmlYSelloPruebas.Certificado();
        var original = Sellador.Sellar(XmlYSelloPruebas.Ingreso(), certificado).Sellado!;
        var leido = LectorDeComprobante.Leer(Encoding.UTF8.GetBytes(original.Xml));
        var nueva = new DateTime(2026, 12, 6, 10, 30, 0, DateTimeKind.Unspecified);

        var otro = Sellador.Sellar(leido with { Encabezado = leido.Encabezado with { Fecha = nueva } }, certificado).Sellado!;

        Assert.NotEqual(original.Sello, otro.Sello);
        Assert.Contains("Fecha=\"2026-12-06T10:30:00\"", otro.Xml, StringComparison.Ordinal);
        Assert.Equal(original.Xml.Replace(FormatoFiscal.Fecha(leido.Encabezado.Fecha), "F", StringComparison.Ordinal).Replace(original.Sello, "S", StringComparison.Ordinal),
            otro.Xml.Replace("2026-12-06T10:30:00", "F", StringComparison.Ordinal).Replace(otro.Sello, "S", StringComparison.Ordinal));
        Assert.True(Sellador.Verificar(otro.CadenaOriginal, otro.Sello, certificado));
    }

    [Fact]
    public void Leer_un_xml_con_dtd_no_se_admite()
    {
        Assert.ThrowsAny<System.Xml.XmlException>(() => LectorDeComprobante.Leer(Encoding.UTF8.GetBytes("<!DOCTYPE x [<!ENTITY e \"x\">]><x>&e;</x>")));
    }

    [Theory]
    [InlineData(69, 59, false)]
    [InlineData(70, 0, true)]
    [InlineData(80, 0, true)]
    public void CP_FIS_64_los_mismos_bytes_vencen_a_las_70_horas_de_la_fecha_local(int horas, int minutos, bool vencido)
    {
        // 2026-12-01 08:00 en la Ciudad de México (UTC-6) son las 14:00 UTC.
        var fecha = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Unspecified);
        var ahora = new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero).AddHours(horas).AddMinutes(minutos);

        Assert.Equal(vencido, ReglasDeRecuperacion.VencidoParaLosMismosBytes(fecha, Zona, ahora));
    }

    [Fact]
    public void La_fecha_local_nueva_es_la_hora_del_lugar_de_expedicion_al_segundo()
    {
        var ahora = new DateTimeOffset(2026, 12, 4, 18, 5, 7, 999, TimeSpan.Zero);

        Assert.Equal(new DateTime(2026, 12, 4, 12, 5, 7, DateTimeKind.Unspecified), ReglasDeRecuperacion.FechaLocal(ahora, Zona));
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(2, 2, true)]
    [InlineData(2, 1, false)]
    [InlineData(1, 0, false)]
    public void CP_FIS_64_consta_que_no_se_envio_solo_si_cada_envio_termino_sin_salir(long envios, long sinSalir, bool consta)
    {
        Assert.Equal(consta, ReglasDeRecuperacion.ConstaQueNoSeEnvio(envios, sinSalir));
    }

    [Fact]
    public void CP_FIS_64_no_existe_dos_veces_cuenta_solo_con_10_minutos_entre_una_y_otra()
    {
        var t0 = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

        var primera = ReglasDeRecuperacion.TrasNoExiste(0, null, t0);
        Assert.Equal((1, t0), primera);
        var pronto = ReglasDeRecuperacion.TrasNoExiste(primera.Veces, primera.Desde, t0.AddMinutes(9).AddSeconds(59));
        Assert.Equal((1, t0), pronto);
        Assert.False(ReglasDeRecuperacion.ConstaPorBusqueda(pronto.Veces));
        var segunda = ReglasDeRecuperacion.TrasNoExiste(pronto.Veces, pronto.Desde, t0.AddMinutes(10));
        Assert.Equal((2, t0), segunda);
        Assert.True(ReglasDeRecuperacion.ConstaPorBusqueda(segunda.Veces));

        // Un «no se sabe» reinicia la cuenta (veces = 0): la siguiente vuelve a ser la primera.
        Assert.Equal((1, t0.AddHours(1)), ReglasDeRecuperacion.TrasNoExiste(0, null, t0.AddHours(1)));
    }
}
