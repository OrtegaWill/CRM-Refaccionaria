using Plataforma.Fiscal.Dominio.Armado;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>IT-750 (DEC-296 punto 1; SPEC-VEN-004 §5, BR-VEN-007): descripción del concepto con la unidad. Formato literal de P2, escrito aquí (L4).</summary>
public sealed class DescripcionConUnidadPruebas
{
    [Fact]
    public void BR_VEN_007_sin_unidad_el_texto_es_identico_al_de_entrada()
    {
        Assert.Equal("Balata delantera", DescripcionConUnidad.Componer("Balata delantera", null, null));
        Assert.Equal("Balata delantera", DescripcionConUnidad.Componer("Balata delantera", "  ", ""));
    }

    [Fact]
    public void BR_VEN_007_con_unidad_el_formato_es_el_de_P2()
    {
        Assert.Equal("Balata delantera — Unidad: ECO-12, Tracto rojo", DescripcionConUnidad.Componer("Balata delantera", "ECO-12", "Tracto rojo"));
    }

    [Fact]
    public void BR_VEN_007_unidad_sin_descripcion_o_sin_identificador_no_deja_comas_ni_vacios()
    {
        Assert.Equal("Balata — Unidad: ECO-12", DescripcionConUnidad.Componer("Balata", "ECO-12", null));
        Assert.Equal("Balata — Unidad: Tracto rojo", DescripcionConUnidad.Componer("Balata", "", "Tracto rojo"));
        Assert.DoesNotContain("Unidad:", DescripcionConUnidad.Componer("Balata", null, null), StringComparison.Ordinal);
    }

    [Fact]
    public void BR_VEN_007_en_los_maximos_el_resultado_no_pasa_de_1000_y_el_producto_queda_intacto()
    {
        var producto = new string('P', 1000);
        var enElLimite = DescripcionConUnidad.Componer(producto, new string('I', 50), new string('D', 200));
        Assert.Equal(producto, enElLimite);

        var producto900 = new string('P', 900);
        var r = DescripcionConUnidad.Componer(producto900, new string('I', 50), string.Join(' ', Enumerable.Repeat("palabra", 40)));
        Assert.True(r.Length <= 1000);
        Assert.StartsWith(producto900 + " — Unidad: ", r, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"\s$|,$", r);
    }

    [Fact]
    public void BR_VEN_007_el_recorte_no_parte_una_palabra()
    {
        var producto = new string('P', 970);
        var r = DescripcionConUnidad.Componer(producto, "ECO-12", "uno dos tres cuatro");
        Assert.True(r.Length <= 1000);
        Assert.StartsWith(producto, r, StringComparison.Ordinal);
        Assert.EndsWith("ECO-12, uno dos", r, StringComparison.Ordinal);
    }
}
