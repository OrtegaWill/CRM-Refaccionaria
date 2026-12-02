using Plataforma.Compartido;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Terceros;

/// <summary>SPEC-TER-001 §12, pregunta 3: nombre parecido sin acentos ni mayúsculas y con tolerancia de una diferencia.</summary>
public sealed class NombreParecidoPruebas
{
    [Theory]
    [InlineData("  Autopartes   MUÑOZ ", "autopartes munoz")]
    [InlineData("Ñandú", "nandu")]
    [InlineData("ÁÉÍÓÚ üÜ", "aeiou uu")]
    [InlineData("   ", "")]
    public void La_normalizacion_quita_acentos_mayusculas_y_espacios_de_mas(string texto, string esperado) =>
        Assert.Equal(esperado, TextoDeBusqueda.Normalizar(texto));

    [Theory]
    [InlineData("autopartes munoz", "autopartes munoz", true)]
    [InlineData("autopartes munoz", "autopartes munos", true)]
    [InlineData("autopartes munoz", "autopartes munoza", true)]
    [InlineData("autopartes munoz", "autopartes muoz", true)]
    [InlineData("autopartes munoz", "autoparte munoz", true)]
    [InlineData("autopartes munoz", "autopartes munazz", false)]
    [InlineData("autopartes munoz", "autopartes ruiz", false)]
    [InlineData("a", "ab", true)]
    [InlineData("abc", "xyz", false)]
    public void Dos_nombres_son_parecidos_si_difieren_en_una_letra_como_maximo(string a, string b, bool esperado)
    {
        Assert.Equal(esperado, TextoDeBusqueda.DiferenAComoMucho1(a, b));
        Assert.Equal(esperado, TextoDeBusqueda.DiferenAComoMucho1(b, a));
    }
}
