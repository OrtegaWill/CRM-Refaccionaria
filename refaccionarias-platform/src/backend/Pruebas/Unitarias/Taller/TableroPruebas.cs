using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>IT-575 (OC-20; SPEC-TAL-001 §6.1 punto 4; DEC-265 D2 y D3): columnas, días en el estado, retraso, alertas y lo que el expediente muestra de una línea. Reglas puras.</summary>
public sealed class TableroPruebas
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Las_columnas_siguen_el_ciclo_de_vida_y_solo_rechazada_y_terminada_son_condicionales()
    {
        Assert.Equal(
            ["recibida", "en_diagnostico", "presupuestada", "rechazada", "autorizada", "en_proceso", "en_espera_refaccion", "en_control_calidad", "terminada", "lista_entrega"], Tablero.Columnas);
        Assert.Equal(["rechazada", "terminada"], Tablero.Columnas.Where(c => !Tablero.SiempreVisible(c)));
        Assert.DoesNotContain("entregada", Tablero.Columnas);
        Assert.DoesNotContain("cancelada", Tablero.Columnas);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(23, 0)]
    [InlineData(24, 1)]
    [InlineData(73, 3)]
    [InlineData(-5, 0)]
    public void Dias_en_el_estado_son_dias_completos_y_nunca_negativos(int horas, int dias) =>
        Assert.Equal(dias, Tablero.DiasEnEstado(Ahora, Ahora.AddHours(-horas)));

    [Fact]
    public void Retraso_solo_con_fecha_prometida_vencida()
    {
        Assert.True(Tablero.Retrasada(Ahora, Ahora.AddMinutes(-1)));
        Assert.False(Tablero.Retrasada(Ahora, Ahora));
        Assert.False(Tablero.Retrasada(Ahora, Ahora.AddDays(1)));
        Assert.False(Tablero.Retrasada(Ahora, null));
    }

    [Fact]
    public void Las_alertas_van_siempre_en_el_mismo_orden()
    {
        Assert.Equal(
            ["retraso", "complementarioPendiente", "sinAceptacion", "presupuestoVencido", "refaccionFaltante", "incidencia", "tramoAbierto"],
            Tablero.Alertas(true, true, true, true, true, true, true));
        Assert.Empty(Tablero.Alertas(false, false, false, false, false, false, false));
        Assert.Equal(["sinAceptacion", "tramoAbierto"], Tablero.Alertas(false, false, true, false, false, false, true));
    }

    [Fact]
    public void El_expediente_muestra_refacciones_consumidas_y_trabajos_autorizados_o_realizados()
    {
        Assert.True(Tablero.RefaccionVisible("refaccion", 2m));
        Assert.False(Tablero.RefaccionVisible("refaccion", 0m)); // presupuestada sin consumo
        Assert.False(Tablero.RefaccionVisible("mano_obra", 1m));
        Assert.True(Tablero.TrabajoVisible("mano_obra", "autorizada"));
        Assert.True(Tablero.TrabajoVisible("concepto", "realizada"));
        Assert.False(Tablero.TrabajoVisible("mano_obra", "propuesta"));
        Assert.False(Tablero.TrabajoVisible("mano_obra", "cancelada"));
        Assert.False(Tablero.TrabajoVisible("refaccion", "realizada"));
    }
}
