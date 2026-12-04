using Plataforma.Fiscal.Aplicacion;
using Plataforma.Fiscal.Aplicacion.Globales;
using Plataforma.Fiscal.Aplicacion.Impresion;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>IT-092: reglas puras de la factura global (SPEC-FIS-001 §6.1 punto 12; CP-FIS-70) y el menor de la revisión de IT-090 (claves largas en el PDF).</summary>
public sealed class SeleccionDeGlobalPruebas
{
    private static readonly ImpuestoCorrespondido Iva = new("IVA", 16m, "002", "Tasa");

    private static DocumentoParaIntegracion Doc(
        string folio, decimal total, decimal impuestos, int dia = 1, string estado = "confirmado", bool credito = false, decimal saldo = 0m, bool devuelto = false,
        string moneda = "MXN", string impuesto = "IVA", Guid? id = null)
    {
        var linea = new LineaDeDocumento(
            Guid.NewGuid(), Guid.NewGuid(), "producto", "P-1", "Pieza", new UnidadCopiada("PZA", "Pieza"), 1m, Guid.NewGuid(), total, new DescuentoElegido("ninguno", 0m, 0m),
            total, total - impuestos, impuestos == 0m ? [] : [new ImpuestoCalculado(impuesto, "IVA", 16m, impuestos)], total, null, null, null, false, 0m, []);
        var d = new DocumentoVentaDetalle(
            id ?? Guid.NewGuid(), folio, estado, "principal", null, new PersonaNombrada(Guid.NewGuid(), "PUBLICO"), new PersonaNombrada(Guid.NewGuid(), "V"), null, moneda, true,
            total - impuestos, 0m, impuestos, total, credito, credito ? total : 0m, saldo, [linea], null, new DevueltoDeDocumento(devuelto ? total : 0m, devuelto), 1, DateTimeOffset.UnixEpoch);
        return new DocumentoParaIntegracion(d, new DateOnly(2026, 11, dia), 0m, 0m);
    }

    [Fact]
    public void CP_FIS_70_incluidas_mas_excluidas_son_las_ventas_del_periodo_y_cada_excluida_lleva_su_motivo()
    {
        var amparada = Guid.NewGuid();
        var docs = new[]
        {
            Doc("V-2", 116m, 16m, dia: 2),
            Doc("V-1", 58m, 8m, dia: 1),
            Doc("V-3", 116m, 16m, estado: "cancelado"),
            Doc("V-4", 116m, 16m, devuelto: true),
            Doc("V-5", 116m, 16m, credito: true),
            Doc("V-6", 116m, 16m, saldo: 10m),
            Doc("V-7", 0m, 0m),
            Doc("V-8", 116m, 16m, id: amparada),
            Doc("V-9", 116m, 16m, impuesto: "IEPS"),
            Doc("V-10", 116m, 16m, moneda: "USD"),
        };

        var s = SeleccionDeGlobal.Seleccionar(docs, new HashSet<Guid> { amparada }, [Iva]);

        Assert.Equal(docs.Length, s.Incluidas.Count + s.Excluidas.Count);
        Assert.Equal(["V-1", "V-2"], s.Incluidas.Select(v => v.Venta.Folio));
        Assert.Equal(174m, s.Incluidas.Sum(v => v.Venta.Total));
        var motivos = s.Excluidas.ToDictionary(e => e.Folio, e => e.Motivo);
        Assert.Equal(ErroresFiscales.CodigoDocumentoCancelado, motivos["V-3"]);
        Assert.Equal(ErroresFiscales.CodigoDevueltoPorCompleto, motivos["V-4"]);
        Assert.Equal(MotivosDeGlobal.ACredito, motivos["V-5"]);
        Assert.Equal(ErroresFiscales.CodigoPendienteDeCobro, motivos["V-6"]);
        Assert.Equal(MotivosDeGlobal.TotalEnCero, motivos["V-7"]);
        Assert.Equal(MotivosDeGlobal.ConComprobante, motivos["V-8"]);
        Assert.Equal(ErroresFiscales.CodigoClavesFaltantes, motivos["V-9"]);
        Assert.Equal(ErroresFiscales.CodigoMonedaNoAdmitida, motivos["V-10"]);
    }

    [Fact]
    public void BR_FIS_001_la_venta_lleva_sus_grupos_de_impuesto_del_sat_con_base_y_monto()
    {
        var v = Assert.Single(SeleccionDeGlobal.Seleccionar([Doc("V-1", 116m, 16m)], new HashSet<Guid>(), [Iva]).Incluidas).Venta;

        Assert.Equal((100m, 16m, 116m), (v.Subtotal, v.Impuestos, v.Total));
        var g = Assert.Single(v.Grupos);
        Assert.Equal(("002", "Tasa", 16m, 100m, 16m), (g.Impuesto, g.TipoFactor, g.Tasa, g.Base, g.Importe));
    }

    [Fact]
    public void Punto_12_sin_impuestos_la_venta_lleva_el_objeto_de_sus_conceptos_y_solo_se_excluye_si_falta_o_difieren()
    {
        var igual = DosLineas("V-1");
        var difiere = DosLineas("V-2");
        var falta = DosLineas("V-3");
        var objetos = new Dictionary<Guid, string>
        {
            [igual.Documento.Lineas[0].ConceptoId] = "01",
            [igual.Documento.Lineas[1].ConceptoId] = "01",
            [difiere.Documento.Lineas[0].ConceptoId] = "01",
            [difiere.Documento.Lineas[1].ConceptoId] = "03",
            [falta.Documento.Lineas[0].ConceptoId] = "01",
        };

        var s = SeleccionDeGlobal.Seleccionar([igual, difiere, falta], new HashSet<Guid>(), [Iva], objetos);

        Assert.Equal("01", Assert.Single(s.Incluidas).Venta.ObjetoImpSinImpuestos);
        Assert.Equal([("V-2", "BR-FIS-005"), ("V-3", "BR-FIS-005")], s.Excluidas.Select(x => (x.Folio, x.Motivo)));
    }

    private static DocumentoParaIntegracion DosLineas(string folio)
    {
        var d = Doc(folio, 50m, 0m);
        var l = d.Documento.Lineas[0];
        return d with { Documento = d.Documento with { Lineas = [l, l with { Id = Guid.NewGuid(), ConceptoId = Guid.NewGuid() }] } };
    }

    [Theory]
    [InlineData(null, "2026-11-01", "2026-11-30", ErroresDeGlobal.CodigoSinPeriodicidad)]
    [InlineData("", "2026-11-01", "2026-11-30", ErroresDeGlobal.CodigoSinPeriodicidad)]
    [InlineData("semanal", "2026-11-02", "2026-11-08", ErroresDeGlobal.CodigoSinPeriodicidad)]
    [InlineData("diaria", "2026-11-01", "2026-11-02", ErroresDeGlobal.CodigoPeriodoNoValido)]
    [InlineData("mensual", "2026-11-02", "2026-11-30", ErroresDeGlobal.CodigoPeriodoNoValido)]
    [InlineData("mensual", "2026-11-01", "2026-12-01", ErroresDeGlobal.CodigoPeriodoNoValido)]
    [InlineData("diaria", "2026-11-05", "2026-11-05", null)]
    [InlineData("mensual", "2026-02-01", "2026-02-28", null)]
    public void Punto_12_la_periodicidad_y_el_periodo_se_validan(string? periodicidad, string desde, string hasta, string? codigo)
    {
        var error = SeleccionDeGlobal.ValidarPeriodo(periodicidad, DateOnly.Parse(desde, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(hasta, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal(codigo, error?.Codigo);
    }

    [Fact]
    public void Punto_12_el_periodo_solo_esta_cerrado_si_termina_antes_de_hoy_en_la_sucursal()
    {
        Assert.False(SeleccionDeGlobal.EstaCerrado(new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 30)));
        Assert.True(SeleccionDeGlobal.EstaCerrado(new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 1)));
    }

    [Fact]
    public void T8_las_partes_conservan_el_orden_y_no_pasan_del_maximo_y_la_forma_es_la_de_la_venta_mayor()
    {
        var s = SeleccionDeGlobal.Seleccionar([Doc("B", 116m, 16m, dia: 2), Doc("A", 232m, 32m, dia: 2), Doc("C", 58m, 8m, dia: 1)], new HashSet<Guid>(), [Iva]);

        var partes = SeleccionDeGlobal.Partir(s.Incluidas, 2);

        Assert.Equal([["C", "A"], ["B"]], partes.Select(p => p.Select(v => v.Venta.Folio).ToArray()).ToArray());
        Assert.Equal("A", SeleccionDeGlobal.MayorImporte(partes[0]).Venta.Folio);
    }

    [Fact]
    public void IT_090_una_clave_larga_sin_espacios_se_parte_en_la_celda_sin_cambiar_el_texto()
    {
        const string Clave = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123 corta";

        var trozos = GeneradorDePdfDeComprobante.Trozos(Clave);

        Assert.Equal(Clave, string.Concat(trozos));
        Assert.All(trozos, t => Assert.All(t.Split(' '), p => Assert.True(p.Length <= GeneradorDePdfDeComprobante.CaracteresPorPalabraEnCelda)));
        Assert.Equal(["P-1"], GeneradorDePdfDeComprobante.Trozos("P-1"));
    }
}
