using System.Text.Json.Nodes;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Dominio.Armado;
using Xunit;
using static Plataforma.Pruebas.Unitarias.Fiscal.DatosDePrueba;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>IT-424 (FX4, SPEC-FIS-002 §6.1.1) e IT-592: la solicitud al proveedor que sella él, con importes y nombres de campo escritos a mano (L4).</summary>
public sealed class ConvertidorDeSolicitudPruebas
{
    private const string Emisor = "mer_inventado_01";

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
        var (bytes, error) = ConvertidorDeSolicitud.Convertir(Armado(), Emisor);

        Assert.Null(error);
        var json = JsonNode.Parse(bytes!)!.AsObject();
        var items = json["items"]!.AsArray();
        Assert.Equal(2, items.Count);
        Assert.Equal((2m, 45m, 0.16m), (items[0]!["quantity"]!.GetValue<decimal>(), items[0]!["unitPrice"]!.GetValue<decimal>(), items[0]!["ivaRate"]!.GetValue<decimal>()));
        Assert.Equal((3m, 33.333333m, 0.16m), (items[1]!["quantity"]!.GetValue<decimal>(), items[1]!["unitPrice"]!.GetValue<decimal>(), items[1]!["ivaRate"]!.GetValue<decimal>()));
        Assert.Equal("2026-12-03T10:30:00", json["fecha"]!.GetValue<string>());
        Assert.Equal(
            ["merchantId", "fecha", "serie", "folio", "formaPago", "usoCfdi", "receiver", "items", "pricesIncludeTax", "lineDecimals", "metodoPago"], json.Select(p => p.Key));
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
        var json = JsonNode.Parse(ConvertidorDeSolicitud.Convertir(r.Comprobante!, Emisor).Bytes!)!.AsObject();
        var items = json["items"]!.AsArray();

        Assert.True(items[0]!["ivaExempt"]!.GetValue<bool>());
        Assert.Equal(0.16m, items[1]!["ivaRate"]!.GetValue<decimal>());
        Assert.Equal(0.08m, items[1]!["iepsRate"]!.GetValue<decimal>());

        var raro = r.Comprobante! with { Conceptos = [r.Comprobante.Conceptos[0] with { Traslados = [new TrasladoDeConcepto("001", "Tasa", 0.1m, 100m, 10m)] }] };
        Assert.Equal(ConvertidorDeSolicitud.ErrorSinSoporte, ConvertidorDeSolicitud.Convertir(raro, Emisor).Error!.Codigo);
    }

    [Fact]
    public void CP_FIS_126_un_concepto_con_descuento_no_se_convierte()
    {
        var conDescuento = ArmadorDeIngreso.Armar(Encabezado(), [Linea(1m, 90m, 10m, Tasa(Iva, 16m, 14.4m))], 104.4m, false, 2).Comprobante!;

        Assert.Equal(ConvertidorDeSolicitud.ErrorSinSoporte, ConvertidorDeSolicitud.Convertir(conDescuento, Emisor).Error!.Codigo);
    }

    [Theory]
    [InlineData(1000, true)]
    [InlineData(1001, false)]
    public void CP_FIS_128_mil_conceptos_se_arman_y_mil_uno_no(int conceptos, bool seArma)
    {
        var modelo = Armado().Conceptos[0];
        var comprobante = Armado() with { Conceptos = [.. Enumerable.Repeat(modelo, conceptos)] };

        var (bytes, error) = ConvertidorDeSolicitud.Convertir(comprobante, Emisor);

        Assert.Equal(seArma, bytes is not null);
        Assert.Equal(seArma ? null : ConvertidorDeSolicitud.ErrorDemasiadosConceptos, error?.Codigo);
    }

    [Fact]
    public void CP_FIS_135_volver_a_armar_cambia_solo_la_fecha()
    {
        var (bytes, _) = ConvertidorDeSolicitud.Convertir(Armado(), Emisor);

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

    [Fact]
    public void IT592_la_factura_lleva_emisor_receptor_serie_folio_forma_metodo_uso_y_claves_por_concepto()
    {
        var json = JsonNode.Parse(ConvertidorDeSolicitud.Convertir(Armado(), Emisor).Bytes!)!.AsObject();

        Assert.Equal("mer_inventado_01", json["merchantId"]!.GetValue<string>());
        Assert.Equal(("A", "1001", "01", "PUE", "S01"), (json["serie"]!.GetValue<string>(), json["folio"]!.GetValue<string>(), json["formaPago"]!.GetValue<string>(),
            json["metodoPago"]!.GetValue<string>(), json["usoCfdi"]!.GetValue<string>()));
        Assert.Equal("""{"rfc":"XAXX010101000","name":"PUBLICO EN GENERAL","zip":"64000","regimenFiscal":"616"}""", json["receiver"]!.ToJsonString());
        var item = json["items"]![0]!.AsObject();
        Assert.Equal(("25171500", "H87", "Pieza", "Refaccion de prueba", "P-1"), (item["productCode"]!.GetValue<string>(), item["unitCode"]!.GetValue<string>(),
            item["unit"]!.GetValue<string>(), item["description"]!.GetValue<string>(), item["noIdentificacion"]!.GetValue<string>()));
        Assert.Null(json["informacionGlobal"]);
        Assert.Null(json["cfdiRelacionados"]);
        Assert.Null(json["relatedUuid"]);
        Assert.False(ConvertidorDeSolicitud.EsNotaDeCredito(ConvertidorDeSolicitud.Convertir(Armado(), Emisor).Bytes!));
    }

    // Mutación 1 de la ficha: sin clave de producto, sin receptor o sin emisor en el proveedor no se arma (nunca se manda con un hueco ni con un valor deducido).
    [Theory]
    [InlineData("productCode")]
    [InlineData("unitCode")]
    [InlineData("description")]
    [InlineData("receiver")]
    [InlineData("merchantId")]
    [InlineData("formaPago")]
    public void IT592_sin_un_dato_obligatorio_la_solicitud_no_se_arma(string falta)
    {
        var c = Armado();
        var k = c.Conceptos[0];
        var (comprobante, emisor) = falta switch
        {
            "productCode" => (c with { Conceptos = [k with { ClaveProdServ = "" }, c.Conceptos[1]] }, Emisor),
            "unitCode" => (c with { Conceptos = [c.Conceptos[0], k with { ClaveUnidad = " " }] }, Emisor),
            "description" => (c with { Conceptos = [k with { Descripcion = "" }] }, Emisor),
            "receiver" => (c with { Encabezado = c.Encabezado with { Receptor = c.Encabezado.Receptor with { Rfc = "" } } }, Emisor),
            "formaPago" => (c with { Encabezado = c.Encabezado with { FormaPago = null } }, Emisor),
            _ => (c, (string?)null),
        };

        var (bytes, error) = ConvertidorDeSolicitud.Convertir(comprobante, emisor);

        Assert.Null(bytes);
        Assert.Equal(ConvertidorDeSolicitud.ErrorFaltaDato, error!.Codigo);
    }

    [Fact]
    public void IT592_la_global_lleva_informacion_global_con_anio_numerico()
    {
        var c = Armado() with { Encabezado = Encabezado(global: new InformacionGlobal("01", "12", "2026")) };

        var json = JsonNode.Parse(ConvertidorDeSolicitud.Convertir(c, Emisor).Bytes!)!.AsObject();

        Assert.Equal("""{"periodicidad":"01","meses":"12","anio":2026}""", json["informacionGlobal"]!.ToJsonString());
        Assert.Equal("XAXX010101000", json["receiver"]!["rfc"]!.GetValue<string>());
    }

    [Fact]
    public void IT592_la_sustitucion_lleva_cfdiRelacionados_04()
    {
        var c = Armado() with { Encabezado = Encabezado(relacionados: new Relacionados("04", ["0B6A3F1E-2C4D-4E5F-8A9B-1C2D3E4F5A6B"])) };

        var json = JsonNode.Parse(ConvertidorDeSolicitud.Convertir(c, Emisor).Bytes!)!.AsObject();

        Assert.Equal("""{"tipoRelacion":"04","uuids":["0B6A3F1E-2C4D-4E5F-8A9B-1C2D3E4F5A6B"]}""", json["cfdiRelacionados"]!.ToJsonString());
    }

    [Fact]
    public void IT592_el_egreso_es_nota_de_credito_con_relatedUuid_y_sin_metodo_ni_cfdiRelacionados()
    {
        var c = Armado() with { Encabezado = Encabezado("E", new Relacionados("01", ["0B6A3F1E-2C4D-4E5F-8A9B-1C2D3E4F5A6B"])) };

        var (bytes, error) = ConvertidorDeSolicitud.Convertir(c, Emisor);

        Assert.Null(error);
        var json = JsonNode.Parse(bytes!)!.AsObject();
        Assert.Equal(("0B6A3F1E-2C4D-4E5F-8A9B-1C2D3E4F5A6B", "01"), (json["relatedUuid"]!.GetValue<string>(), json["tipoRelacion"]!.GetValue<string>()));
        Assert.Null(json["metodoPago"]);
        Assert.Null(json["cfdiRelacionados"]);
        Assert.True(ConvertidorDeSolicitud.EsNotaDeCredito(bytes!));

        var sinRelacion = c with { Encabezado = c.Encabezado with { Relacionados = null } };
        Assert.Equal(ConvertidorDeSolicitud.ErrorSinSoporte, ConvertidorDeSolicitud.Convertir(sinRelacion, Emisor).Error!.Codigo);
    }

    [Fact]
    public void IT592_un_concepto_con_dos_tasas_de_iva_no_se_arma()
    {
        var c = Armado();
        var k = c.Conceptos[0];
        var doble = c with { Conceptos = [k with { Traslados = [.. k.Traslados, new TrasladoDeConcepto("002", "Tasa", 0m, 10m, 0m)] }] };

        Assert.Equal(ConvertidorDeSolicitud.ErrorSinSoporte, ConvertidorDeSolicitud.Convertir(doble, Emisor).Error!.Codigo);
    }
}
