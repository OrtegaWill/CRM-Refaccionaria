using Plataforma.Core.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>DEC-184 (sobre DEC-143, punto 1): las series de facturación usan F, G y H, y ninguna letra del catálogo se repite.</summary>
public sealed class SeriesDeFolioPruebas
{
    [Theory]
    [InlineData("fis.ingreso", 'F')]
    [InlineData("fis.global", 'G')]
    [InlineData("fis.egreso", 'H')]
    public void DEC_184_las_series_de_facturacion_tienen_su_letra(string tipo, char letra)
    {
        Assert.Equal(letra, SeriesDeFolio.LetraDe(tipo));
        Assert.Equal("S1" + letra + "-", SeriesDeFolio.Prefijo("S1", letra));
    }

    [Fact]
    public void DEC_184_ni_las_letras_ni_los_tipos_del_catalogo_se_repiten()
    {
        Assert.Equal(SeriesDeFolio.Catalogo.Count, SeriesDeFolio.Catalogo.Select(c => c.Letra).Distinct().Count());
        Assert.Equal(SeriesDeFolio.Catalogo.Count, SeriesDeFolio.Catalogo.Select(c => c.Tipo).Distinct().Count());
    }

    [Fact]
    public void DEC_184_las_series_de_facturacion_no_se_crean_solas()
    {
        Assert.False(SeriesDeFolio.SeCreaSola("fis.ingreso"));
        Assert.False(SeriesDeFolio.SeCreaSola("fis.global"));
        Assert.False(SeriesDeFolio.SeCreaSola("fis.egreso"));
    }
}
