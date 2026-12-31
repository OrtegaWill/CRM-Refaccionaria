using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>CP-DEMO-206: la búsqueda de secretos sobre volcados escritos a mano, sin base de datos.</summary>
public sealed class BusquedaDeSecretosPruebas
{
    private const string Codigo = "50131628";

    private const string Catalogo = "INSERT INTO `fis_catalogo_valor` VALUES (1,'c_ClaveProdServ','50131628','Queso'),(2,'c_ClaveProdServ','50131629','Kq7mZr2T');\n";

    [Fact]
    public void CP_DEMO_206_P1_El_codigo_que_solo_esta_en_el_catalogo_no_es_fuga() =>
        Assert.Empty(BusquedaDeSecretos.Fugas(Catalogo, [Codigo]));

    [Fact]
    public void CP_DEMO_206_P2_El_codigo_ademas_en_otra_tabla_es_fuga() =>
        Assert.Equal([Codigo], BusquedaDeSecretos.Fugas(Catalogo + """INSERT INTO `core_idempotencia` VALUES (1,'{\"codigo\":\"50131628\"}');""" + "\n", [Codigo]));

    [Fact]
    public void CP_DEMO_206_P3_Una_tabla_de_nombre_parecido_al_catalogo_se_revisa() =>
        Assert.Equal([Codigo], BusquedaDeSecretos.Fugas("INSERT INTO `fis_catalogo_version` VALUES (1,'50131628');\n", [Codigo]));

    [Fact]
    public void CP_DEMO_206_P4_Una_contrasena_dentro_del_catalogo_es_fuga() =>
        Assert.Equal(["Kq7mZr2T"], BusquedaDeSecretos.Fugas(Catalogo, ["Kq7mZr2T"]));

    [Fact]
    public void CP_DEMO_206_P5_El_codigo_dentro_de_un_numero_mas_largo_no_es_fuga_y_delimitado_si()
    {
        Assert.Empty(BusquedaDeSecretos.Fugas("INSERT INTO `cat_concepto` VALUES (1,9950131628001);\n", [Codigo]));
        Assert.Equal([Codigo], BusquedaDeSecretos.Fugas("INSERT INTO `cat_concepto` VALUES (1,'50131628');\n", [Codigo]));
        Assert.Equal([Codigo], BusquedaDeSecretos.Fugas("INSERT INTO `cat_concepto` VALUES (1,'codigo=50131628');\n", [Codigo]));
    }

    [Theory]
    [InlineData("-- codigo 50131628\n")]
    [InlineData("    SET @codigo = '50131628';\n")]
    public void CP_DEMO_206_P6_Una_linea_que_no_es_INSERT_se_revisa(string linea) =>
        Assert.Equal([Codigo], BusquedaDeSecretos.Fugas(Catalogo + linea, [Codigo]));
}
