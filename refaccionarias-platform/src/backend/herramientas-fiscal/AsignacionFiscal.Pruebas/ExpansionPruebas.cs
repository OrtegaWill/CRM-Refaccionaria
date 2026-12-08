using Xunit;

namespace Plataforma.Herramientas.AsignacionFiscal.Pruebas;

public sealed class ExpansionPruebas
{
    private const string Hoja = Datos.Encabezado +
        "balata,2,a,b,c,99000001,H87,16,\n" +
        "filtro,1,a,,,99000002,H87,0,\n" +
        "Eléctrico,1,a,,,99000002,H87,exento,\n";

    private static string Expandir(Carpeta c, string hoja, string excepciones, out int codigo, string catalogo = Datos.CatalogoDemo)
    {
        var args = new[]
        {
            "expandir", "--catalogo", c.Escribir("cat.csv", catalogo), "--hoja", c.Escribir("hoja.csv", hoja),
            "--excepciones", c.Escribir("exc.csv", excepciones), "--catalogo-sat-productos", c.Escribir("sp.csv", Datos.SatProductos),
            "--catalogo-sat-unidades", c.Escribir("su.csv", Datos.SatUnidades), "--salida", Path.Combine(c.Ruta, "o"),
        };
        codigo = Datos.Correr(args, out var salida, out _);
        Assert.DoesNotContain("Balata", salida, StringComparison.Ordinal);
        return salida;
    }

    private static TablaCsv Resultado(Carpeta c, string archivo = "catalogo-con-datos-fiscales.csv") =>
        LectorCsv.Leer(c.Leer(Path.Combine("o", archivo)));

    private static string Valor(TablaCsv t, string codigo, string columna) => t.Valor(t.Filas.Single(f => t.Valor(f, "codigo") == codigo), columna);

    private const string SinExcepciones = "codigo,clave_prod_serv_sat,clave_unidad_sat,tasa_iva\n";

    [Fact]
    public void AC_451_Expande_la_familia_a_cada_producto_en_el_formato_de_la_plantilla()
    {
        using var c = new Carpeta();
        Expandir(c, Hoja, SinExcepciones, out var codigo);
        Assert.Equal(0, codigo);
        var t = Resultado(c);
        Assert.Equal(
            ["codigo", "nombre", "tipo", "unidad", "clave_prod_serv_sat", "clave_unidad_sat", "tasa_iva", "precio_lista", "costo", "existencia_inicial"],
            t.Encabezado);
        Assert.Equal("99000001", Valor(t, "D-001", "clave_prod_serv_sat"));
        Assert.Equal("99000001", Valor(t, "D-002", "clave_prod_serv_sat"));
        Assert.Equal("0", Valor(t, "D-003", "tasa_iva"));
        Assert.Equal("exento", Valor(t, "D-004", "tasa_iva"));
        Assert.Equal("Foco, \"H4\" 24V DEMO", Valor(t, "D-004", "nombre"));
        Assert.All(t.Filas, f => Assert.True(
            t.Valor(f, "precio_lista").Length == 0 && t.Valor(f, "costo").Length == 0 && t.Valor(f, "existencia_inicial").Length == 0));
    }

    [Fact]
    public void AC_451_La_excepcion_manda_sobre_la_familia_solo_en_los_campos_que_trae()
    {
        using var c = new Carpeta();
        Expandir(c, Hoja, SinExcepciones + "D-002,99000002,,exento\n", out var codigo);
        Assert.Equal(0, codigo);
        var t = Resultado(c);
        Assert.Equal("99000002", Valor(t, "D-002", "clave_prod_serv_sat"));
        Assert.Equal("exento", Valor(t, "D-002", "tasa_iva"));
        Assert.Equal("H87", Valor(t, "D-002", "clave_unidad_sat"));
        Assert.Equal("99000001", Valor(t, "D-001", "clave_prod_serv_sat"));
        Assert.Equal("16", Valor(t, "D-001", "tasa_iva"));
    }

    [Theory]
    [InlineData("12345", "H87", "16", "formato_invalido", "clave_prod_serv_sat")]
    [InlineData("9900000A", "H87", "16", "formato_invalido", "clave_prod_serv_sat")]
    [InlineData("99999999", "H87", "16", "no_existe_en_catalogo_sat", "clave_prod_serv_sat")]
    [InlineData("99000003", "H87", "16", "vencida", "clave_prod_serv_sat")]
    [InlineData("99000004", "H87", "16", "aun_no_vigente", "clave_prod_serv_sat")]
    [InlineData("99000001", "ZZZ", "16", "no_existe_en_catalogo_sat", "clave_unidad_sat")]
    [InlineData("99000001", "H", "16", "formato_invalido", "clave_unidad_sat")]
    [InlineData("99000001", "H87", "8", "tasa_fuera_de_lista", "tasa_iva")]
    [InlineData("99000001", "H87", "16%", "tasa_fuera_de_lista", "tasa_iva")]
    public void AC_451_Cada_tipo_de_error_se_detecta_y_la_clave_invalida_no_se_escribe(string clave, string unidad, string tasa, string motivo, string campo)
    {
        using var c = new Carpeta();
        var hoja = Datos.Encabezado + $"filtro,1,a,,,{clave},{unidad},{tasa},\n";
        Expandir(c, hoja, SinExcepciones, out var codigo);
        Assert.Equal(1, codigo);
        var problemas = Resultado(c, "problemas-de-expansion.csv");
        Assert.Contains(problemas.Filas, f => problemas.Valor(f, "codigo") == "D-003" && problemas.Valor(f, "campo") == campo && problemas.Valor(f, "motivo") == motivo);
        Assert.Equal(string.Empty, Valor(Resultado(c), "D-003", campo));
    }

    [Fact]
    public void AC_451_Tasa_exento_se_acepta_sin_importar_mayusculas_y_sale_canonica()
    {
        using var c = new Carpeta();
        Expandir(c, Datos.Encabezado + "Eléctrico,1,a,,,99000001,H87, EXENTO ,\n", SinExcepciones, out _);
        Assert.Equal("exento", Valor(Resultado(c), "D-004", "tasa_iva"));
    }

    [Fact]
    public void AC_451_Producto_sin_familia_en_la_hoja_es_hueco_y_no_se_inventa_nada()
    {
        using var c = new Carpeta();
        var salida = Expandir(c, Datos.Encabezado + "balata,2,a,b,c,99000001,H87,16,\n", SinExcepciones, out var codigo);
        Assert.Equal(1, codigo);
        var t = Resultado(c);
        Assert.Equal(string.Empty, Valor(t, "D-003", "clave_prod_serv_sat"));
        Assert.Equal(string.Empty, Valor(t, "D-003", "clave_unidad_sat"));
        Assert.Equal(string.Empty, Valor(t, "D-003", "tasa_iva"));
        Assert.Contains("huecos: 6", salida, StringComparison.Ordinal);
    }

    [Fact]
    public void AC_451_Unidad_por_omision_solo_si_la_hoja_la_trae()
    {
        using var c = new Carpeta();
        Expandir(c, Datos.Encabezado + "balata,2,a,b,c,99000001,,16,\n", SinExcepciones, out var codigo);
        Assert.Equal(1, codigo);
        Assert.Equal(string.Empty, Valor(Resultado(c), "D-001", "clave_unidad_sat"));
    }

    [Fact]
    public void AC_451_Excepcion_de_codigo_inexistente_y_codigo_duplicado_son_problemas()
    {
        using var c = new Carpeta();
        Expandir(c, Hoja, SinExcepciones + "NO-EXISTE,99000001,H87,16\n", out var codigo, Datos.CatalogoDemo + "D-001,Balata repetida DEMO,\n");
        Assert.Equal(1, codigo);
        var p = Resultado(c, "problemas-de-expansion.csv");
        Assert.Contains(p.Filas, f => p.Valor(f, "motivo") == "excepcion_sin_producto");
        Assert.Contains(p.Filas, f => p.Valor(f, "motivo") == "codigo_duplicado" && p.Valor(f, "codigo") == "D-001");
    }

    [Fact]
    public void AC_451_Hoja_o_excepciones_con_llave_repetida_es_uso_incorrecto()
    {
        using var c = new Carpeta();
        Expandir(c, Hoja + "balata,1,a,,,99000002,H87,0,\n", SinExcepciones, out var codigo);
        Assert.Equal(2, codigo);
        Expandir(c, Hoja, SinExcepciones + "D-001,99000002,,\nD-001,99000001,,\n", out codigo);
        Assert.Equal(2, codigo);
    }

    [Fact]
    public void AC_451_Reproducible_misma_entrada_misma_salida()
    {
        using var c = new Carpeta();
        Expandir(c, Hoja, SinExcepciones, out _);
        var primero = File.ReadAllBytes(Path.Combine(c.Ruta, "o", "catalogo-con-datos-fiscales.csv"));
        Expandir(c, Hoja, SinExcepciones, out _);
        Assert.Equal(primero, File.ReadAllBytes(Path.Combine(c.Ruta, "o", "catalogo-con-datos-fiscales.csv")));
    }

    [Fact]
    public void AC_451_Catalogo_SAT_con_fechas_mal_escritas_o_sin_columnas_es_uso_incorrecto()
    {
        Assert.Throws<UsoIncorrectoException>(() => CatalogoSat.DeTexto("clave,descripcion,fecha_inicio,fecha_fin\n99000001,x,01/01/2020,\n"));
        using var c = new Carpeta();
        var ruta = c.Escribir("s.csv", "clave,descripcion\n99000001,x\n");
        Assert.Throws<UsoIncorrectoException>(() => CatalogoSat.Cargar(ruta, "x"));
    }
}
