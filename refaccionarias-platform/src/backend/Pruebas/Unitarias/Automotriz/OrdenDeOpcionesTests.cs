using Plataforma.Automotriz.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Automotriz;

/// <summary>DEC-127 puntos 7 y 8, BR-AUT-004: el orden de las opciones y la dirección de las referencias cruzadas, con literales propios.</summary>
public sealed class OrdenDeOpcionesTests
{
    private static ClaveDeOrden K(string? compat, bool? stock, int nivel, string opcion, string codigo) => new(compat, stock, nivel, opcion, codigo, Guid.Empty);

    private static string[] Ordenar(params ClaveDeOrden[] claves) => [.. claves.OrderBy(c => c, OrdenDeOpciones.Instancia).Select(c => c.Codigo)];

    [Fact]
    public void DEC_127_lo_que_hay_en_existencia_va_antes_que_la_mejor_calidad_sin_existencia()
    {
        var orden = Ordenar(K(null, false, 4, "original", "A-ORIGINAL-SIN"), K(null, true, 4, "generica", "B-GENERICA-CON"), K(null, true, 4, "equivalente", "C-EQUIVALENTE-CON"));

        Assert.Equal(["C-EQUIVALENTE-CON", "B-GENERICA-CON", "A-ORIGINAL-SIN"], orden);
    }

    [Fact]
    public void DEC_127_a_igual_existencia_va_original_equivalente_y_generica()
    {
        var orden = Ordenar(K(null, true, 5, "generica", "A"), K(null, true, 5, "original", "C"), K(null, true, 5, "equivalente", "B"));

        Assert.Equal(["C", "B", "A"], orden);
    }

    [Fact]
    public void DEC_127_la_pieza_reemplazada_con_existencia_va_antes_que_su_sustituto()
    {
        // Buscar la vieja la encuentra directo (nivel 5) y al sustituto por referencia cruzada (nivel 6).
        var orden = Ordenar(K(null, true, 6, "original", "NUEVA"), K(null, true, 5, "original", "VIEJA"));

        Assert.Equal(["VIEJA", "NUEVA"], orden);
    }

    [Fact]
    public void Sin_existencia_conocida_la_existencia_no_ordena()
    {
        var orden = Ordenar(K(null, null, 5, "generica", "A"), K(null, null, 4, "generica", "B"), K(null, null, 4, "original", "C"));

        Assert.Equal(["C", "B", "A"], orden);
    }

    [Fact]
    public void Con_vehiculo_aplica_va_antes_que_verificar_y_este_antes_que_sin_aplicacion()
    {
        var orden = Ordenar(K("sinAplicacion", true, 1, "original", "C"), K("verificar", true, 5, "generica", "B"), K("aplica", false, 7, "generica", "A"));

        Assert.Equal(["A", "B", "C"], orden);
    }

    [Fact]
    public void El_empate_se_resuelve_por_codigo_y_por_identificador_para_que_la_paginacion_sea_estable()
    {
        var a = new ClaveDeOrden(null, true, 5, "original", "X", new Guid("00000000-0000-0000-0000-000000000002"));
        var b = new ClaveDeOrden(null, true, 5, "original", "X", new Guid("00000000-0000-0000-0000-000000000001"));

        Assert.Equal([b, a], new[] { a, b }.OrderBy(c => c, OrdenDeOpciones.Instancia));
        Assert.Equal(0, OrdenDeOpciones.Instancia.Compare(a, a));
    }

    [Theory]
    [InlineData("equivalente", "bidireccional", true, "equivalente")]
    [InlineData("equivalente", "bidireccional", false, "equivalente")]
    [InlineData("sustitucion", "origenADestino", true, "sustituyeA")]
    [InlineData("sustitucion", "origenADestino", false, "sustituidoPor")]
    [InlineData("sustitucion", "bidireccional", true, "equivalente")]
    public void BR_AUT_004_la_sustitucion_solo_tiene_sustituto_en_el_sentido_origen_a_destino(string tipo, string direccion, bool buscadoEsOrigen, string esperado)
    {
        Assert.Equal(esperado, RelacionesDeCruce.Desde(tipo, direccion, buscadoEsOrigen));
    }
}
