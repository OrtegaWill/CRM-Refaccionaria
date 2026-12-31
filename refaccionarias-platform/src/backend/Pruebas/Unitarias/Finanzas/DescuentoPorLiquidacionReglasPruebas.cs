using Plataforma.Finanzas.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Finanzas;

/// <summary>IT-1245: cálculo y reparto del descuento por liquidación (SPEC-FIN-001 §15.2 y §15.3, R-DL-2 a R-DL-6; DEC-142). Importes sintéticos y literales propios (L4).</summary>
public sealed class DescuentoPorLiquidacionReglasPruebas
{
    private static List<DocumentoAbierto> Documentos(params decimal[] saldos) => [.. saldos.Select((s, i) => new DocumentoAbierto(new Guid(i + 1, 0, 0, new byte[8]), s))];

    public static TheoryData<decimal[], bool, decimal, decimal, decimal[]> Ejemplos => new()
    {
        { [500m, 300m], false, 100m, 100m, [62.50m, 37.50m] },
        { [500m, 300m], true, 10m, 80m, [50m, 30m] },
        { [100m, 100m, 100m], false, 100m, 100m, [33.34m, 33.33m, 33.33m] },
        { [0.10m, 0.10m, 0.10m], true, 15m, 0.05m, [0.03m, 0.01m, 0.01m] },
        // Más de un centavo sobrante: todos al más antiguo mientras los admita.
        { [100m, 100m, 100m], false, 0.02m, 0.02m, [0.02m, 0m, 0m] },
        // El más antiguo no admite más que su saldo.
        { [0.01m, 1m, 1m], false, 2m, 2m, [0.01m, 1m, 0.99m] },
    };

    [Theory]
    [MemberData(nameof(Ejemplos))]
    public void AC_FIN_08_R_DL_3_y_R_DL_6_el_descuento_sale_del_total_y_los_centavos_van_al_mas_antiguo_que_los_admita(
        decimal[] saldos, bool esPorcentaje, decimal valor, decimal descuento, decimal[] reparto)
    {
        var documentos = Documentos(saldos);
        Assert.Equal(descuento, ReglasDeFinanzas.CalcularDescuento(saldos.Sum(), esPorcentaje, valor));
        var partes = ReglasDeFinanzas.RepartirDescuento(documentos, descuento);
        Assert.Equal(reparto, partes.Select(p => p.Importe));
        Assert.Equal(documentos.Select(d => d.Id), partes.Select(p => p.DocumentoId));
    }

    [Theory]
    [InlineData("10.00", "0.01", "0.00")]
    [InlineData("0.30", "15", "0.05")]
    [InlineData("0.50", "1", "0.01")]
    [InlineData("0.50", "5", "0.03")]
    [InlineData("0.49", "1", "0.00")]
    public void R_DL_3_DEC_142_el_porcentaje_se_redondea_una_sola_vez_y_mitad_hacia_arriba(string saldo, string porcentaje, string esperado)
    {
        var c = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal(decimal.Parse(esperado, c), ReglasDeFinanzas.CalcularDescuento(decimal.Parse(saldo, c), true, decimal.Parse(porcentaje, c)));
    }

    [Theory]
    [InlineData(true, "0", false)]
    [InlineData(true, "-1", false)]
    [InlineData(true, "0.01", true)]
    [InlineData(true, "99.99", true)]
    [InlineData(true, "100", false)]
    [InlineData(true, "100.5", false)]
    [InlineData(true, "10.123", false)]
    [InlineData(false, "0", false)]
    [InlineData(false, "150", true)]
    [InlineData(false, "10.001", false)]
    public void R_DL_2_el_valor_tiene_limites_y_dos_decimales(bool esPorcentaje, string valor, bool valido) =>
        Assert.Equal(valido, ReglasDeFinanzas.EsValorDeDescuentoValido(esPorcentaje, decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void R_DL_6_en_todo_reparto_la_suma_es_el_descuento_y_ninguna_parte_pasa_de_su_saldo()
    {
        var azar = new Random(1245);
        for (var vuelta = 0; vuelta < 3_000; vuelta++)
        {
            var saldos = Enumerable.Range(0, azar.Next(1, 9)).Select(_ => azar.Next(1, azar.Next(2) == 0 ? 20 : 5_000_000) / 100m).ToArray();
            var total = saldos.Sum();
            var descuento = azar.Next(1, (int)(total * 100m) + 1) / 100m;
            var partes = ReglasDeFinanzas.RepartirDescuento(Documentos(saldos), descuento);
            Assert.Equal(descuento, partes.Sum(p => p.Importe));
            for (var i = 0; i < saldos.Length; i++)
            {
                Assert.InRange(partes[i].Importe, 0m, saldos[i]);
                Assert.Equal(partes[i].Importe, decimal.Round(partes[i].Importe, 2));

                // Nunca por debajo de lo proporcional truncado.
                Assert.True(partes[i].Importe >= decimal.Floor(saldos[i] * descuento / total * 100m) / 100m);
            }
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("10.01")]
    public void R_DL_6_un_descuento_de_cero_o_mayor_que_el_saldo_no_se_reparte(string descuento) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ReglasDeFinanzas.RepartirDescuento(Documentos(4m, 6m), decimal.Parse(descuento, System.Globalization.CultureInfo.InvariantCulture)));
}
