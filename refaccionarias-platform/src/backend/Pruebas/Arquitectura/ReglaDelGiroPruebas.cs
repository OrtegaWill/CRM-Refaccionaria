using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>Regla (c): el núcleo no menciona el giro (NFR-MAN-02). Criterio 8 de IT-001.</summary>
public sealed class ReglaDelGiroPruebas : IDisposable
{
    private static readonly IReadOnlyList<System.Reflection.Assembly> CodigoCore =
        [.. CodigoDescubierto.Ensamblados.Where(a => a.GetName().Name!.StartsWith("Plataforma.Core.", StringComparison.Ordinal))];

    private readonly string _carpeta = Directory.CreateTempSubdirectory("giro-").FullName;

    public void Dispose() => Directory.Delete(_carpeta, recursive: true);

    [Fact]
    public void Se_vigilan_las_cinco_capas_de_core()
    {
        Assert.Equal(5, CodigoCore.Count);
    }

    [Fact]
    public void Los_nombres_compilados_de_core_no_mencionan_el_giro()
    {
        var resultado = ReglasArquitectura.NombresSinGiro(CodigoCore, "Plataforma.Core");
        Assert.True(resultado.Cumple, resultado.ToString());
    }

    [Fact]
    public void El_codigo_fuente_y_los_guiones_de_core_no_mencionan_el_giro()
    {
        var plataforma = ReglasArquitectura.RaizDePlataforma();
        foreach (var carpeta in new[]
        {
            Path.Combine(plataforma, "src", "backend", "Modulos", "Core"),
            Path.Combine(plataforma, "database", "migrations", "core"),
        })
        {
            Assert.True(Directory.Exists(carpeta), $"No existe {carpeta}");
            var resultado = ReglasArquitectura.ArchivosSinGiro(carpeta);
            Assert.True(resultado.Cumple, resultado.ToString());
        }
    }

    [Fact]
    public void AC_IT001_8_un_tipo_del_nucleo_con_nombre_del_giro_hace_fallar_la_prueba()
    {
        var resultado = ReglasArquitectura.NombresSinGiro([typeof(ReglaDelGiroPruebas).Assembly], "Plataforma.Pruebas.Arquitectura.Casos.Core");
        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("'producto'", StringComparison.Ordinal));
        Assert.Contains(resultado.Violaciones, v => v.Contains("'vehiculo'", StringComparison.Ordinal));
        Assert.Contains(resultado.Violaciones, v => v.Contains("orden de servicio", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT001_8_una_tabla_del_giro_en_un_guion_sql_de_core_hace_fallar_la_prueba()
    {
        File.WriteAllText(Path.Combine(_carpeta, "0001_crea_tabla.sql"), "CREATE TABLE core_producto (id BINARY(16));");
        var resultado = ReglasArquitectura.ArchivosSinGiro(_carpeta);
        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("'producto'", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT001_8_una_palabra_del_giro_en_un_comentario_o_texto_de_codigo_hace_fallar_la_prueba()
    {
        File.WriteAllText(Path.Combine(_carpeta, "Clase.cs"), "// Aquí va la lógica del Taller automotriz\nclass A { }");
        var resultado = ReglasArquitectura.ArchivosSinGiro(_carpeta);
        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("'taller'", StringComparison.Ordinal));
        Assert.Contains(resultado.Violaciones, v => v.Contains("'automotriz'", StringComparison.Ordinal));
    }

    public static TheoryData<string> TodasLasPalabras() => [.. ReglasArquitectura.PalabrasProhibidas.Order(StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(TodasLasPalabras))]
    public void Cada_palabra_de_la_lista_se_detecta_en_un_identificador_y_en_un_guion(string palabra)
    {
        var identificador = "Core" + char.ToUpperInvariant(palabra[0]) + palabra[1..] + "Servicio";
        Assert.Contains(palabra, ReglasArquitectura.BuscarGiro(identificador));
        Assert.Contains(palabra, ReglasArquitectura.BuscarGiro($"CREATE TABLE core_{palabra} (id INT);"));
    }

    [Theory]
    [InlineData("Producto", "producto")]
    [InlineData("class Venta", "venta")]
    [InlineData("TotalVentas", "ventas")]
    [InlineData("Vehículo", "vehiculo")]
    [InlineData("ParteDelCuerpo", "parte")]
    [InlineData("OrdenDeServicio", "orden de servicio")]
    [InlineData("Factura", "factura")]
    public void La_lista_cubre_cada_palabra_de_arquitectura_core_seccion_1(string texto, string esperada)
    {
        Assert.Contains(esperada, ReglasArquitectura.BuscarGiro(texto));
    }

    [Fact]
    public void AC_IT001_8_una_clase_Venta_en_core_hace_fallar_la_prueba()
    {
        File.WriteAllText(Path.Combine(_carpeta, "Venta.cs"), "namespace Plataforma.Core.Dominio; public sealed class Venta;");
        Assert.False(ReglasArquitectura.ArchivosSinGiro(_carpeta).Cumple);
    }

    [Theory]
    [InlineData("FacturarVenta", "facturar")]
    [InlineData("YaFacturado", "facturado")]
    [InlineData("se_facturan_los_folios", "facturan")]
    [InlineData("BuscarPorVIN", "vin")]
    [InlineData("PlacaDelCliente", "placa")]
    [InlineData("CodigoOEM", "oem")]
    [InlineData("AftermarketEquivalente", "aftermarket")]
    [InlineData("ÓrdenDeServicio", "orden de servicio")]
    public void Las_formas_que_el_revisor_comprobo_se_detectan(string texto, string esperada)
    {
        Assert.Contains(esperada, ReglasArquitectura.BuscarGiro(texto));
    }

    [Theory]
    [InlineData("AUTO_INCREMENT")]
    [InlineData("RegistroTecnico")]
    [InlineData("Vinculo")]
    [InlineData("Empresa")]
    public void Palabras_legitimas_del_nucleo_no_se_marcan(string texto)
    {
        Assert.Empty(ReglasArquitectura.BuscarGiro(texto));
    }

    [Theory]
    [InlineData("ProductoVehiculo", true)]
    [InlineData("core_vehículo", true)]
    [InlineData("FacturaCFDI", true)]
    [InlineData("Producción", false)]
    [InlineData("Departamento", false)]
    [InlineData("Repartes", false)]
    [InlineData("Saturación", false)]
    [InlineData("Terceros", false)]
    public void El_buscador_compara_palabras_completas_sin_acentos(string texto, bool debeEncontrar)
    {
        Assert.Equal(debeEncontrar, ReglasArquitectura.BuscarGiro(texto).Count > 0);
    }
}
