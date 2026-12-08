using System.Text.Json;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Sincronizacion;

/// <summary>IT-430 (SYN-04): comparación de totales por módulo de la línea base y la conciliación (SPEC-SYN-002 §8.6 paso 5, §8.10). Literales propios (L4).</summary>
public sealed class ComparadorDeTotalesPruebas
{
    private static Dictionary<string, decimal> T(params (string, decimal)[] pares) => pares.ToDictionary(p => p.Item1, p => p.Item2);

    [Fact]
    public void IT430_totales_iguales_no_dejan_diferencias()
    {
        Assert.Empty(ComparadorDeTotales.Comparar("pruebad", T(("ventas", 3m), ("importe", 2417.63m)), T(("importe", 2417.63m), ("ventas", 3m))));
    }

    [Fact]
    public void IT430_una_diferencia_nombra_el_modulo_el_total_y_los_dos_valores()
    {
        var d = Assert.Single(ComparadorDeTotales.Comparar("pruebad", T(("ventas", 3m), ("importe", 2417.63m)), T(("ventas", 3m), ("importe", 2417.62m))));

        Assert.Equal(new DiferenciaDeTotal("pruebad", "importe", 2417.63m, 2417.62m), d);
    }

    [Fact]
    public void IT430_una_clave_ausente_en_un_lado_cuenta_como_cero_y_se_reporta_si_el_otro_no_es_cero()
    {
        Assert.Empty(ComparadorDeTotales.Comparar("pruebad", T(("cancelaciones", 0m)), T()));
        var d = Assert.Single(ComparadorDeTotales.Comparar("pruebad", T(), T(("cancelaciones", 1m))));

        Assert.Equal(new DiferenciaDeTotal("pruebad", "cancelaciones", null, 1m), d);
    }

    [Fact]
    public void IT430_lee_los_totales_de_un_objeto_json_y_un_valor_que_no_es_objeto_es_vacio()
    {
        Assert.Equal(2417.63m, ComparadorDeTotales.Leer(JsonElement.Parse("{\"importe\":2417.63}"))["importe"]);
        Assert.Empty(ComparadorDeTotales.Leer(JsonElement.Parse("[]")));
    }
}
