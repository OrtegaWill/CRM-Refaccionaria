using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>IT-536 (OC-17; SPEC-TAL-004 §6.1 punto 4): las reglas puras del control de calidad.</summary>
public sealed class CalidadPruebas
{
    [Fact]
    public void SPEC_TAL_004_6_1_punto_4_resultados_en_camel_case_en_la_api_y_snake_case_en_la_base()
    {
        Assert.Equal(("pasa", "no_pasa", null), (Calidad.Resultado("pasa"), Calidad.Resultado("noPasa"), Calidad.Resultado("no_pasa")));
        Assert.Equal(("noPasa", "pasa"), (Calidad.ResultadoApi("no_pasa"), Calidad.ResultadoApi("pasa")));
        Assert.Equal(("correcta", "incorrecta", "no_aplica", null), (Calidad.ResultadoDePrueba("correcta"), Calidad.ResultadoDePrueba("incorrecta"), Calidad.ResultadoDePrueba("noAplica"), Calidad.ResultadoDePrueba("bien")));
        Assert.Equal("noAplica", Calidad.ResultadoDePruebaApi("no_aplica"));
    }

    [Fact]
    public void SPEC_TAL_004_6_1_punto_4_rondas_estado_pruebas_y_nota()
    {
        Assert.All(EstadosDeOrden.Todos, e => Assert.Equal(e == "en_control_calidad", Calidad.AdmiteRevisar(e)));
        Assert.True(Calidad.AdmiteRonda(null, "pasa"));
        Assert.True(Calidad.AdmiteRonda("no_pasa", "pasa"));
        Assert.True(Calidad.AdmiteRonda("pasa", "no_pasa"));
        Assert.False(Calidad.AdmiteRonda("pasa", "pasa"));
        PruebaDeCalidad[] mala = [new("Frenado", "incorrecta", null, null)];
        Assert.False(Calidad.PruebasPermitenPasar("pasa", mala));
        Assert.True(Calidad.PruebasPermitenPasar("no_pasa", mala));
        Assert.True(Calidad.PruebasPermitenPasar("pasa", [new("Luces", "no_aplica", null, null)]));
        Assert.Equal([true, true, false, false, false], new[] { "no", "mal", "si", "regular", null }.Select(Calidad.ExigeNota));
    }
}
