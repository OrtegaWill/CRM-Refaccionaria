using Xunit;

namespace Plataforma.Herramientas.AsignacionFiscal.Pruebas;

public sealed class ReportePruebas
{
    private const string Enc = "codigo,nombre,tipo,unidad,clave_prod_serv_sat,clave_unidad_sat,tasa_iva,precio_lista,costo,existencia_inicial\n";

    private static int Reportar(Carpeta c, string catalogo, out string salida, bool conSat = true, string? familias = null, string? carpetaSalida = null)
    {
        var args = new List<string> { "reporte", "--catalogo-con-datos-fiscales", c.Escribir("f.csv", catalogo) };
        if (conSat)
        {
            args.AddRange(["--catalogo-sat-productos", c.Escribir("sp.csv", Datos.SatProductos), "--catalogo-sat-unidades", c.Escribir("su.csv", Datos.SatUnidades)]);
        }

        if (familias is not null)
        {
            args.AddRange(["--familias", c.Escribir("fam.csv", familias)]);
        }

        if (carpetaSalida is not null)
        {
            args.AddRange(["--salida", carpetaSalida]);
        }

        return Datos.Correr([.. args], out salida, out _);
    }

    [Fact]
    public void AC_451_Reporte_completo_sale_con_codigo_0()
    {
        using var c = new Carpeta();
        var codigo = Reportar(c, Enc + "A,DEMO a,,,99000001,H87,16,,,\nB,DEMO b,,,99000002,XBX,exento,,,\n", out var salida);
        Assert.Equal(0, codigo);
        Assert.Contains("Huecos: 0", salida, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("A,DEMO a,,,,H87,16,,,\n", "Huecos: 1")]
    [InlineData("A,DEMO a,,,99000001,,16,,,\n", "Huecos: 1")]
    [InlineData("A,DEMO a,,,99000001,H87,,,,\n", "Huecos: 1")]
    [InlineData("A,DEMO a,,,99999999,H87,16,,,\n", "inválidas o vencidas: 1")]
    [InlineData("A,DEMO a,,,99000003,H87,16,,,\n", "inválidas o vencidas: 1")]
    [InlineData("A,DEMO a,,,99000001,H87,12,,,\n", "Tasas fuera de lista: 1")]
    [InlineData("A,DEMO a,,,99000001,H87,16,,,\nA,DEMO b,,,99000001,H87,16,,,\n", "duplicados: 1")]
    public void AC_451_Cada_problema_da_codigo_1_y_se_cuenta(string filas, string esperado)
    {
        using var c = new Carpeta();
        var codigo = Reportar(c, Enc + filas, out var salida);
        Assert.Equal(1, codigo);
        Assert.Contains(esperado, salida, StringComparison.Ordinal);
        Assert.DoesNotContain("DEMO", salida, StringComparison.Ordinal);
    }

    [Fact]
    public void AC_451_Sin_catalogo_SAT_solo_valida_formato_y_lo_dice()
    {
        using var c = new Carpeta();
        Assert.Equal(0, Reportar(c, Enc + "A,DEMO a,,,99999999,H87,16,,,\n", out var salida, conSat: false));
        Assert.Contains("solo se validó el formato", salida, StringComparison.Ordinal);
        Assert.Equal(1, Reportar(c, Enc + "A,DEMO a,,,1234,H87,16,,,\n", out _, conSat: false));
    }

    [Fact]
    public void AC_451_Usos_incorrectos_dan_codigo_2()
    {
        using var c = new Carpeta();
        Assert.Equal(2, Datos.Correr([], out _, out _));
        Assert.Equal(2, Datos.Correr(["otro"], out _, out _));
        Assert.Equal(2, Datos.Correr(["reporte"], out _, out _));
        Assert.Equal(2, Datos.Correr(["reporte", "--catalogo-con-datos-fiscales", Path.Combine(c.Ruta, "no.csv")], out _, out var err));
        Assert.Equal(2, Datos.Correr(["reporte", "--catalogo-con-datos-fiscales", c.Escribir("a.csv", Enc), "--raro", "x"], out _, out _));
        Assert.Equal(2, Datos.Correr(["reporte", "--catalogo-con-datos-fiscales", c.Escribir("b.csv", "codigo,nombre\nA,x\n")], out _, out _));
        Assert.Equal(2, Datos.Correr(["reporte", "--catalogo-con-datos-fiscales", c.Escribir("c.csv", Enc), "--fecha", "ayer"], out _, out _));
        Assert.DoesNotContain("DEMO", err, StringComparison.Ordinal);
        Assert.Equal(2, Datos.Correr(["expandir"], out _, out _));
        Assert.Equal(2, Datos.Correr(["hoja-contador", "--catalogo", c.Escribir("d.csv", "nombre\nx\n"), "--salida", Path.Combine(c.Ruta, "s")], out _, out _));
    }

    [Fact]
    public void AC_451_Resumen_por_familia_y_detalle_se_escriben_solo_en_la_carpeta_pedida()
    {
        using var c = new Carpeta();
        var sal = Path.Combine(c.Ruta, "r");
        var codigo = Reportar(c, Enc + "A,DEMO a,,,99000001,H87,16,,,\nB,DEMO b,,,,H87,16,,,\nC,DEMO c,,,99000001,H87,99,,,\n", out var salida,
            familias: "codigo,familia\nA,balata\nB,balata\nC,filtro\n", carpetaSalida: sal);
        Assert.Equal(1, codigo);
        Assert.DoesNotContain("balata", salida, StringComparison.Ordinal);
        var fam = LectorCsv.Leer(File.ReadAllText(Path.Combine(sal, "reporte-por-familia.csv")));
        var balata = fam.Filas.Single(f => fam.Valor(f, "familia") == "balata");
        Assert.Equal("2", fam.Valor(balata, "productos"));
        Assert.Equal("1", fam.Valor(balata, "completos"));
        Assert.Equal("1", fam.Valor(balata, "con_huecos"));
        var filtro = fam.Filas.Single(f => fam.Valor(f, "familia") == "filtro");
        Assert.Equal("1", fam.Valor(filtro, "con_claves_invalidas"));
        var det = LectorCsv.Leer(File.ReadAllText(Path.Combine(sal, "reporte-detalle.csv")));
        Assert.Equal(2, det.Filas.Count);
    }

    [Fact]
    public void AC_451_De_punta_a_punta_hoja_expansion_y_reporte_con_la_misma_fecha_dan_0()
    {
        using var c = new Carpeta();
        var cat = c.Escribir("cat.csv", Datos.CatalogoDemo);
        var s = Path.Combine(c.Ruta, "s");
        Datos.Correr(["hoja-contador", "--catalogo", cat, "--salida", s], out _, out _);
        var hoja = Datos.Encabezado + "balata,2,a,b,c,99000001,H87,16,\nfiltro,1,a,,,99000002,H87,0,\nEléctrico,1,a,,,99000002,H87,exento,\n";
        var o = Path.Combine(c.Ruta, "o");
        Assert.Equal(0, Datos.Correr(["expandir", "--catalogo", cat, "--hoja", c.Escribir("h.csv", hoja), "--excepciones", Path.Combine(s, "excepciones-por-producto.csv"),
            "--catalogo-sat-productos", c.Escribir("sp.csv", Datos.SatProductos), "--catalogo-sat-unidades", c.Escribir("su.csv", Datos.SatUnidades), "--salida", o], out _, out _));
        Assert.Equal(0, Datos.Correr(["reporte", "--catalogo-con-datos-fiscales", Path.Combine(o, "catalogo-con-datos-fiscales.csv"), "--familias", Path.Combine(o, "familia-por-producto.csv"),
            "--catalogo-sat-productos", Path.Combine(c.Ruta, "sp.csv"), "--catalogo-sat-unidades", Path.Combine(c.Ruta, "su.csv")], out _, out _));
    }
}
