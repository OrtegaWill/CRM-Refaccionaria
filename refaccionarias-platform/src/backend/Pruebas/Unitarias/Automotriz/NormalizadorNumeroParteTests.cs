using Plataforma.Automotriz.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Automotriz;

/// <summary>BR-AUT-003, AC-AUT-01 y SPEC-AUT-001 §6.1 y §10: la tabla de casos de la única función que normaliza números. Los números son inventados.</summary>
public sealed class NormalizadorNumeroParteTests
{
    private static readonly ReglaDeMarca QuitaCeros = new("Marca de prueba", QuitarCerosIzquierda: true);

    [Theory(Timeout = 10_000)]
    [InlineData("PRB-0001", "PRB0001")]
    [InlineData("prb 0001", "PRB0001")]
    [InlineData("  prb-0001  ", "PRB0001")]
    [InlineData("PRB0001", "PRB0001")]
    [InlineData("prb.0001/a", "PRB0001A")]
    [InlineData("a_b-c d", "ABCD")]
    [InlineData("0001", "0001")]
    [InlineData("é-1", "É1")]
    [InlineData("---", "")]
    [InlineData("   ", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void BR_AUT_003_sin_regla_de_marca_solo_mayusculas_y_sin_signos(string? entrada, string esperado) =>
        Assert.Equal(esperado, NormalizadorNumeroParte.Normalizar(entrada));

    [Theory(Timeout = 10_000)]
    [InlineData("0001", "1")]
    [InlineData("00-12", "12")]
    [InlineData("PRB-0001", "PRB0001")]
    [InlineData("0A0", "A0")]
    [InlineData("000", "000")]
    [InlineData("0", "0")]
    public void BR_AUT_003_con_regla_de_marca_los_ceros_a_la_izquierda_no_cuentan_pero_el_numero_nunca_queda_vacio(string entrada, string esperado) =>
        Assert.Equal(esperado, NormalizadorNumeroParte.Normalizar(entrada, QuitaCeros));

    [Fact(Timeout = 10_000)]
    public void AC_AUT_01_tres_formas_de_escribir_el_mismo_numero_dan_el_mismo_valor() =>
        Assert.Single(new[] { "PRB-0001", "prb 0001", "PRB0001" }.Select(n => NormalizadorNumeroParte.Normalizar(n)).Distinct());

    [Fact(Timeout = 10_000)]
    public void BR_AUT_003_la_normalizacion_no_depende_de_la_cultura()
    {
        var anterior = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            Assert.Equal("PRB-I".Replace("-", string.Empty, StringComparison.Ordinal), NormalizadorNumeroParte.Normalizar("prb-i"));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = anterior;
        }
    }

    [Fact(Timeout = 10_000)]
    public void BR_AUT_003_las_variantes_son_la_base_y_lo_que_las_reglas_cambian_sin_repetidos()
    {
        var reglas = new[] { QuitaCeros, new ReglaDeMarca("Otra marca de prueba", true), new ReglaDeMarca("Marca sin ceros", false) };

        Assert.Equal(["0001", "1"], NormalizadorNumeroParte.Variantes("00-01", reglas));
        Assert.Equal(["PRB1"], NormalizadorNumeroParte.Variantes("prb1", reglas));
        Assert.Empty(NormalizadorNumeroParte.Variantes("--", reglas));
    }

    [Fact(Timeout = 10_000)]
    public void BR_AUT_003_variantes_incluye_la_base_y_la_variante_de_ceros()
    {
        var variantes = NormalizadorNumeroParte.Variantes("00-01", [QuitaCeros]);

        Assert.Equal(["0001", "1"], variantes);
    }

    [Theory(Timeout = 10_000)]
    [InlineData("12345678901234567", true)]
    [InlineData("1234567890123456I", false)]
    [InlineData("1234567890123456", false)]
    [InlineData("1234567890123456O", false)]
    [InlineData("ABC", false)]
    public void FR_AUT_011_el_formato_de_17_caracteres_sin_I_O_ni_Q_solo_se_anota(string serie, bool estandar) =>
        Assert.Equal(estandar, IdentificadoresDeVehiculo.TieneFormatoEstandar(serie));

    [Theory(Timeout = 10_000)]
    [InlineData(" ab 12 ", "AB12")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void FR_AUT_011_la_serie_y_la_placa_se_guardan_en_mayusculas_y_sin_espacios(string? entrada, string? esperado) =>
        Assert.Equal(esperado, IdentificadoresDeVehiculo.Limpiar(entrada));
}
