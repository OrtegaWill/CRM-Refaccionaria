using Plataforma.Fiscal.Aplicacion.Cola;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Fiscal;

/// <summary>SPEC-FIS-001 §6.1 puntos 8 y 14: cuándo se avisa de la cola atrasada y del certificado por vencer. Valores escritos aquí (L4).</summary>
public sealed class AvisosDeColaPruebas
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("12", 12)]
    [InlineData("48", 48)]
    [InlineData(null, 12)]
    [InlineData("", 12)]
    [InlineData("doce", 12)]
    public void Punto_8_horas_de_alerta_de_la_cola(string? valor, int horas) => Assert.Equal(horas, ReglasDeAvisos.HorasDeCola(valor));

    [Fact]
    public void Punto_8_la_cola_esta_atrasada_cuando_pasa_de_las_horas()
    {
        Assert.False(ReglasDeAvisos.Atrasada(Ahora.AddHours(-12), Ahora, 12));
        Assert.True(ReglasDeAvisos.Atrasada(Ahora.AddHours(-12).AddSeconds(-1), Ahora, 12));
    }

    [Theory]
    [InlineData("60", 60)]
    [InlineData("90", 90)]
    [InlineData("10", 30)]
    [InlineData(null, 30)]
    public void Punto_14_el_aviso_del_certificado_empieza_en_el_parametro_y_nunca_despues_de_30_dias(string? valor, int dias) => Assert.Equal(dias, ReglasDeAvisos.DiasDeCertificado(valor));

    [Fact]
    public void Punto_14_avisa_del_certificado_vigente_desde_el_dia_del_umbral()
    {
        Assert.False(ReglasDeAvisos.PorVencer(Ahora.AddDays(60).AddSeconds(1), Ahora, 60));
        Assert.True(ReglasDeAvisos.PorVencer(Ahora.AddDays(60), Ahora, 60));
        Assert.False(ReglasDeAvisos.PorVencer(Ahora.AddSeconds(-1), Ahora, 60));
    }
}
