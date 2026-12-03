using System.Security.Cryptography;
using Plataforma.Fiscal.Dominio.Armado;
using Plataforma.Fiscal.Dominio.Validacion;
using Xunit;
using static Plataforma.Pruebas.Unitarias.Fiscal.DatosDePrueba;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>IT-063: factura global (SPEC-FIS-001 §6.1 puntos 10 y 12; S4) y huellas de los archivos oficiales del SAT guardados.</summary>
public sealed class ArmadoDeGlobalPruebas
{
    private static EncabezadoDeComprobante Global() => Encabezado(global: new InformacionGlobal("01", "12", "2026"));

    [Fact]
    public void BR_FIS_001_una_venta_con_una_tasa_es_un_concepto_con_los_centavos_del_documento()
    {
        var r = ArmadorDeGlobal.Armar(Global(), [new VentaParaGlobal("F-1", 100.01m, 16m, 116.01m, [new GrupoDeVenta(Iva, "Tasa", 16m, 100.0123m, 16.0019m)])]);

        Assert.Null(r.Error);
        var c = Assert.Single(r.Comprobante!.Conceptos);
        Assert.Equal(("01010101", "F-1", 1m, "ACT", "Venta", 100.01m, 100.01m), (c.ClaveProdServ, c.NoIdentificacion, c.Cantidad, c.ClaveUnidad, c.Descripcion, c.ValorUnitario, c.Importe));
        Assert.Equal((100.01m, 16m), (c.Traslados[0].Base, c.Traslados[0].Importe));
        Assert.Equal((100.01m, 16m, 116.01m), (r.Comprobante.SubTotal, r.Comprobante.TotalImpuestosTrasladados, r.Comprobante.Total));
    }

    [Fact]
    public void BR_FIS_001_los_valores_fijos_de_la_global_son_los_de_la_guia_del_sat()
    {
        var r = Global().Receptor;

        Assert.Equal(("XAXX010101000", "PUBLICO EN GENERAL", "616", "S01"), (ValoresDeLaGlobal.RfcReceptor, ValoresDeLaGlobal.NombreReceptor, ValoresDeLaGlobal.RegimenReceptor, ValoresDeLaGlobal.UsoCfdi));
        Assert.Equal(("PUE", "01", "I"), (ValoresDeLaGlobal.Metodo, ValoresDeLaGlobal.Exportacion, ValoresDeLaGlobal.TipoDeComprobante));
        Assert.Equal("64000", r.DomicilioFiscal);
    }

    [Fact]
    public void BR_FIS_001_con_dos_tasas_los_centavos_se_reparten_por_el_mayor_residuo_y_en_empate_la_tasa_menor_primero()
    {
        // Subtotal 100.00: las bases a seis decimales son 60.004 y 39.996; sus pisos suman 99.99 y el centavo que falta va a la de mayor residuo (39.996, residuo 0.0096).
        var venta = new VentaParaGlobal("F-2", 100m, 12.8m, 112.8m, [new GrupoDeVenta(Iva, "Tasa", 16m, 60.004m, 9.60064m), new GrupoDeVenta(Iva, "Tasa", 8m, 39.996m, 3.19968m)]);

        var r = ArmadorDeGlobal.Armar(Global(), [venta]);

        Assert.Null(r.Error);
        var t = r.Comprobante!.Conceptos[0].Traslados;
        Assert.Equal((39.99m + 0.01m, 8m / 100m), (t[0].Base, t[0].Tasa));
        Assert.Equal(60m, t[1].Base);
        Assert.Equal(100m, t.Sum(x => x.Base));
        Assert.Equal(12.8m, t.Sum(x => x.Importe));
        Assert.Empty(ValidadorDeComprobante.Validar(r.Comprobante, 112.8m));
    }

    [Fact]
    public void BR_FIS_001_en_empate_de_residuos_la_tasa_menor_recibe_primero_el_centavo()
    {
        // Subtotal 100.01 con dos bases de 50.005: los pisos suman 100.00 y los residuos son iguales; el centavo que falta es de la tasa 8 %.
        var venta = new VentaParaGlobal("F-3", 100.01m, 12m, 112.01m, [new GrupoDeVenta(Iva, "Tasa", 16m, 50.005m, 8.0008m), new GrupoDeVenta(Iva, "Tasa", 8m, 50.005m, 4.0004m)]);

        var r = ArmadorDeGlobal.Armar(Global(), [venta]);

        Assert.Null(r.Error);
        var t = r.Comprobante!.Conceptos[0].Traslados;
        Assert.Equal((0.08m, 50.01m, 4m), (t[0].Tasa!.Value, t[0].Base, t[0].Importe!.Value));
        Assert.Equal((0.16m, 50m, 8m), (t[1].Tasa!.Value, t[1].Base, t[1].Importe!.Value));
    }

    [Fact]
    public void BR_FIS_001_una_venta_que_no_pasa_el_validador_se_excluye_con_su_motivo_y_nada_desaparece_en_silencio()
    {
        var buena = new VentaParaGlobal("F-1", 100m, 16m, 116m, [new GrupoDeVenta(Iva, "Tasa", 16m, 100m, 16m)]);
        // La base de la segunda tasa queda en 0.00 al repartir los centavos: no cumple «base mayor que cero» y se excluye.
        var chica = new VentaParaGlobal("F-2", 100m, 16m, 116m, [new GrupoDeVenta(Iva, "Tasa", 16m, 99.9999m, 15.999840m), new GrupoDeVenta(Iva, "Tasa", 8m, 0.0001m, 0.000008m)]);

        var r = ArmadorDeGlobal.Armar(Global(), [buena, chica]);

        Assert.Null(r.Error);
        Assert.Single(r.Comprobante!.Conceptos);
        var excluida = Assert.Single(r.Excluidas);
        Assert.Equal("F-2", excluida.Folio);
        Assert.False(string.IsNullOrWhiteSpace(excluida.Motivo));
        Assert.Equal(116m, r.Comprobante.Total);
    }

    [Fact]
    public void BR_FIS_001_sin_ventas_que_pasen_no_hay_global()
    {
        var r = ArmadorDeGlobal.Armar(Global(), []);

        Assert.Null(r.Comprobante);
        Assert.NotNull(r.Error);
    }

    [Fact]
    public void T10_los_archivos_oficiales_del_sat_guardados_son_los_de_origen_md_byte_a_byte()
    {
        var hojas = Huellas(File.ReadAllLines(Path.Combine(ResolvedorDelSat.Raiz, "ORIGEN.md")));
        using var origen = new StreamReader(ValidadorDeEsquema.Abrir("ORIGEN.md"));
        var esquemas = Huellas(origen.ReadToEnd().Split('\n'));

        Assert.True(hojas.Count >= 33);
        Assert.Equal(4, esquemas.Count);
        foreach (var (huella, ruta) in hojas)
        {
            Assert.Equal(huella, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(ResolvedorDelSat.Raiz, ruta.Replace('/', Path.DirectorySeparatorChar))))));
        }

        foreach (var (huella, ruta) in esquemas)
        {
            using var archivo = ValidadorDeEsquema.Abrir(ruta);
            Assert.Equal(huella, Convert.ToHexStringLower(SHA256.HashData(archivo)));
        }
    }

    private static List<(string Huella, string Ruta)> Huellas(IEnumerable<string> lineas) =>
        [.. lineas.Select(l => l.TrimEnd('\r')).Where(l => l.Length > 68 && l[64] == ' ' && l[65] == ' ').Select(l => (l[..64], l[68..]))];

    [Fact]
    public void BR_FIS_005_en_la_global_una_venta_sin_impuestos_toma_su_objeto_de_impuesto_de_los_datos_o_se_excluye()
    {
        var con = new VentaParaGlobal("F-1", 100m, 0m, 100m, [], "03");
        var sin = new VentaParaGlobal("F-2", 100m, 0m, 100m, []);

        var r = ArmadorDeGlobal.Armar(Global(), [con, sin]);

        Assert.Equal("03", Assert.Single(r.Comprobante!.Conceptos).ObjetoImp);
        var excluida = Assert.Single(r.Excluidas);
        Assert.Equal("F-2", excluida.Folio);
        Assert.StartsWith("BR-FIS-005", excluida.Motivo, StringComparison.Ordinal);
    }
}
