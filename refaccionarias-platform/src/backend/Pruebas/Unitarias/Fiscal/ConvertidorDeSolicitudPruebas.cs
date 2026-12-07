using System.Text.Json.Nodes;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Dominio.Armado;
using Xunit;
using static Plataforma.Pruebas.Unitarias.Fiscal.DatosDePrueba;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>IT-424 (FX4, SPEC-FIS-002 §6.1.1): la solicitud al proveedor que sella él, con importes escritos a mano (L4).</summary>
public sealed class ConvertidorDeSolicitudPruebas
{
    // Línea 1: 2 piezas, base neta 90.00 (descuento 10.00 ya dentro), IVA 14.40. Línea 2: 3 piezas, base neta 100.00 (descuento 20.00), IVA 16.00. Total de la venta: 220.40.
    private static Comprobante Armado()
    {
        var r = ArmadorDeIngreso.Armar(Encabezado(), [Linea(2m, 90m, 10m, Tasa(Iva, 16m, 14.4m)), Linea(3m, 100m, 20m, Tasa(Iva, 16m, 16m))], 220.40m, false, 2, descuentoPorConcepto: false);
        Assert.Null(r.Error);
        return r.Comprobante!;
    }

    [Fact]
    public void CP_FIS_126_la_solicitud_lleva_precio_neto_sin_cartDiscount_ni_precios_con_impuesto()
    {
        var (bytes, error) = ConvertidorDeSolicitud.Convertir(Armado());

        Assert.Null(error);
        var json = JsonNode.Parse(bytes!)!.AsObject();
        var items = json["items"]!.AsArray();
        Assert.Equal(2, items.Count);
        Assert.Equal((2m, 45m, 0.16m), (items[0]!["quantity"]!.GetValue<decimal>(), items[0]!["unitPrice"]!.GetValue<decimal>(), items[0]!["ivaRate"]!.GetValue<decimal>()));
        Assert.Equal((3m, 33.333333m, 0.16m), (items[1]!["quantity"]!.GetValue<decimal>(), items[1]!["unitPrice"]!.GetValue<decimal>(), items[1]!["ivaRate"]!.GetValue<decimal>()));
        Assert.Equal("2026-12-03T10:30:00", json["fecha"]!.GetValue<string>());
        Assert.Equal(["items", "pricesIncludeTax", "lineDecimals", "fecha"], json.Select(p => p.Key));
        Assert.False(json["pricesIncludeTax"]!.GetValue<bool>());
        Assert.Equal(6, json["lineDecimals"]!.GetValue<int>());
        Assert.Null(json["cartDiscount"]);
    }

    [Fact]
    public void CP_FIS_126_el_armado_neto_deja_cada_concepto_sin_descuento_con_importe_igual_a_la_base_y_el_total_de_la_venta()
    {
        var c = Armado();

        Assert.All(c.Conceptos, k => Assert.Null(k.Descuento));
        Assert.Equal([90m, 100m], c.Conceptos.Select(k => k.Importe));
        Assert.Null(c.Descuento);
        Assert.Equal(220.40m, c.Total);
    }

    [Fact]
    public void CP_FIS_126_exento_e_ieps_van_en_su_campo_y_un_impuesto_desconocido_no_se_arma()
    {
        var r = ArmadorDeIngreso.Armar(Encabezado(), [Linea(1m, 100m, 0m, Exento()), Linea(1m, 50m, 0m, Tasa(Iva, 16m, 8m), Tasa(Ieps, 8m, 4m))], 162m, false, 2, descuentoPorConcepto: false);
        var json = JsonNode.Parse(ConvertidorDeSolicitud.Convertir(r.Comprobante!).Bytes!)!.AsObject();
        var items = json["items"]!.AsArray();

        Assert.True(items[0]!["ivaExempt"]!.GetValue<bool>());
        Assert.Equal(0.16m, items[1]!["ivaRate"]!.GetValue<decimal>());
        Assert.Equal(0.08m, items[1]!["iepsRate"]!.GetValue<decimal>());

        var raro = r.Comprobante! with { Conceptos = [r.Comprobante.Conceptos[0] with { Traslados = [new TrasladoDeConcepto("001", "Tasa", 0.1m, 100m, 10m)] }] };
        Assert.Equal(ConvertidorDeSolicitud.ErrorSinSoporte, ConvertidorDeSolicitud.Convertir(raro).Error!.Codigo);
    }

    [Fact]
    public void CP_FIS_126_un_concepto_con_descuento_no_se_convierte()
    {
        var conDescuento = ArmadorDeIngreso.Armar(Encabezado(), [Linea(1m, 90m, 10m, Tasa(Iva, 16m, 14.4m))], 104.4m, false, 2).Comprobante!;

        Assert.Equal(ConvertidorDeSolicitud.ErrorSinSoporte, ConvertidorDeSolicitud.Convertir(conDescuento).Error!.Codigo);
    }

    [Theory]
    [InlineData(1000, true)]
    [InlineData(1001, false)]
    public void CP_FIS_128_mil_conceptos_se_arman_y_mil_uno_no(int conceptos, bool seArma)
    {
        var modelo = Armado().Conceptos[0];
        var comprobante = Armado() with { Conceptos = [.. Enumerable.Repeat(modelo, conceptos)] };

        var (bytes, error) = ConvertidorDeSolicitud.Convertir(comprobante);

        Assert.Equal(seArma, bytes is not null);
        Assert.Equal(seArma ? null : ConvertidorDeSolicitud.ErrorDemasiadosConceptos, error?.Codigo);
    }

    [Fact]
    public void CP_FIS_135_volver_a_armar_cambia_solo_la_fecha()
    {
        var (bytes, _) = ConvertidorDeSolicitud.Convertir(Armado());

        var nuevo = ConvertidorDeSolicitud.ConFecha(bytes!, new DateTime(2026, 12, 6, 8, 5, 9));

        var antes = JsonNode.Parse(bytes!)!.AsObject();
        var despues = JsonNode.Parse(nuevo)!.AsObject();
        Assert.Equal("2026-12-06T08:05:09", despues["fecha"]!.GetValue<string>());
        antes.Remove("fecha");
        despues.Remove("fecha");
        Assert.Equal(antes.ToJsonString(), despues.ToJsonString());
    }

    [Theory]
    [InlineData(220.40, 220.40, 1, true)]
    [InlineData(220.41, 220.40, 1, true)]
    [InlineData(220.39, 220.40, 1, true)]
    [InlineData(220.42, 220.40, 1, false)]
    [InlineData(220.38, 220.40, 1, false)]
    [InlineData(220.41, 220.40, 0, false)]
    public void CP_FIS_137_la_tolerancia_es_de_un_centavo_por_comprobante(double proveedor, double armado, int centavos, bool coincide) =>
        Assert.Equal(coincide, ConvertidorDeSolicitud.TotalDentroDeTolerancia((decimal)proveedor, (decimal)armado, centavos));
}
