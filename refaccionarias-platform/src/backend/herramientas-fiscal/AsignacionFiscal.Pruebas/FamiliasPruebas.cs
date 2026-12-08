using Xunit;

namespace Plataforma.Herramientas.AsignacionFiscal.Pruebas;

public sealed class FamiliasPruebas
{
    [Fact]
    public void AC_451_Agrupa_por_primera_palabra_sin_acentos_ni_mayusculas()
    {
        var productos = new[]
        {
            new Producto("1", "Balata", "", "", ""),
            new Producto("2", "  Bálata trasera", "", "", ""),
            new Producto("3", "Filtro de aceite", "", "", ""),
        };
        var g = Agrupador.Agrupar(productos);
        Assert.Equal(2, g.Count);
        Assert.Equal("balata", g[0].Clave);
        Assert.Equal(2, g[0].Cantidad);
        Assert.True(g[0].Inferida);
    }

    [Fact]
    public void AC_451_Familia_dada_no_es_inferida_y_se_compara_sin_acentos()
    {
        var g = Agrupador.Agrupar([new Producto("1", "x", "Eléctrico", "", ""), new Producto("2", "y", "ELECTRICO", "", "")]);
        Assert.Single(g);
        Assert.False(g[0].Inferida);
        Assert.Equal("Eléctrico", g[0].Nombre);
    }

    [Fact]
    public void AC_451_Sin_nombre_ni_familia_va_a_sin_familia()
    {
        var g = Agrupador.Agrupar([new Producto("1", "  ", "", "", "")]);
        Assert.Equal(LectorDeCatalogo.SinFamilia, g[0].Clave);
        Assert.True(g[0].Inferida);
    }

    [Fact]
    public void AC_451_Hoja_contador_escribe_familias_inferidas_vacias_y_excepciones_con_encabezado()
    {
        using var c = new Carpeta();
        var cat = c.Escribir("cat.csv", Datos.CatalogoDemo);
        var sal = Path.Combine(c.Ruta, "o");
        var codigo = Datos.Correr(["hoja-contador", "--catalogo", cat, "--salida", sal], out var salida, out _);
        Assert.Equal(0, codigo);
        var hoja = LectorCsv.Leer(File.ReadAllText(Path.Combine(sal, "hoja-por-familia.csv")));
        Assert.Equal(3, hoja.Filas.Count);
        Assert.Equal("balata", hoja.Valor(hoja.Filas[0], "familia"));
        Assert.Equal("2", hoja.Valor(hoja.Filas[0], "cantidad"));
        Assert.Equal("Balata delantera DEMO", hoja.Valor(hoja.Filas[0], "ejemplo1"));
        Assert.Equal("Balata trasera DEMO", hoja.Valor(hoja.Filas[0], "ejemplo2"));
        Assert.Equal("familia inferida, revisar", hoja.Valor(hoja.Filas[0], "nota"));
        Assert.All(hoja.Filas, f => Assert.True(
            hoja.Valor(f, "clave_prod_serv_sat").Length == 0 && hoja.Valor(f, "clave_unidad_sat").Length == 0 && hoja.Valor(f, "tasa_iva").Length == 0));
        Assert.Contains(hoja.Filas, f => hoja.Valor(f, "familia") == "Eléctrico" && hoja.Valor(f, "nota").Length == 0);
        Assert.Equal("codigo,clave_prod_serv_sat,clave_unidad_sat,tasa_iva\n", File.ReadAllText(Path.Combine(sal, "excepciones-por-producto.csv")).TrimStart('﻿'));
        Assert.DoesNotContain("Balata", salida, StringComparison.Ordinal);
    }

    [Fact]
    public void AC_451_Hoja_contador_es_reproducible()
    {
        using var c = new Carpeta();
        var cat = c.Escribir("cat.csv", Datos.CatalogoDemo);
        Datos.Correr(["hoja-contador", "--catalogo", cat, "--salida", Path.Combine(c.Ruta, "a")], out _, out _);
        Datos.Correr(["hoja-contador", "--catalogo", cat, "--salida", Path.Combine(c.Ruta, "b")], out _, out _);
        Assert.Equal(File.ReadAllBytes(Path.Combine(c.Ruta, "a", "hoja-por-familia.csv")), File.ReadAllBytes(Path.Combine(c.Ruta, "b", "hoja-por-familia.csv")));
    }
}
