using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>IT-530 (OC-15; SPEC-TAL-003 §6.1 puntos 2, 4 y 8, §6.4): estados de la actividad, minutos reales, traslapes y las faltas de «terminar el trabajo». Literales propios (L4).</summary>
public sealed class ActividadesPruebas
{
    private static readonly Guid A = Guid.Parse("01900000-0000-7000-8000-0000000005a1");
    private static readonly Guid B = Guid.Parse("01900000-0000-7000-8000-0000000005b2");
    private static readonly Guid C = Guid.Parse("01900000-0000-7000-8000-0000000005c3");

    [Theory]
    [InlineData("pendiente", "iniciar", true)]
    [InlineData("pausada", "iniciar", true)] // iniciar también reanuda
    [InlineData("en_curso", "iniciar", false)]
    [InlineData("terminada", "iniciar", false)]
    [InlineData("en_curso", "pausar", true)]
    [InlineData("pausada", "pausar", false)]
    [InlineData("pendiente", "pausar", false)]
    [InlineData("en_curso", "terminar", true)]
    [InlineData("pausada", "terminar", true)]
    [InlineData("pendiente", "terminar", false)]
    [InlineData("pendiente", "cancelar", true)]
    [InlineData("en_curso", "cancelar", true)]
    [InlineData("terminada", "cancelar", false)]
    [InlineData("cancelada", "cancelar", false)]
    public void SPEC_TAL_003_6_4_transiciones_de_la_actividad(string estado, string accion, bool admite) => Assert.Equal(admite, Actividades.AdmiteAccion(estado, accion));

    [Theory]
    [InlineData("autorizada", "trabajo", true)]
    [InlineData("en_proceso", "trabajo", true)]
    [InlineData("en_espera_refaccion", "retrabajo", true)]
    [InlineData("en_diagnostico", "diagnostico", true)]
    [InlineData("en_diagnostico", "trabajo", false)] // en diagnóstico, solo las de diagnóstico
    [InlineData("presupuestada", "diagnostico", false)]
    [InlineData("en_control_calidad", "trabajo", false)]
    [InlineData("recibida", "diagnostico", false)]
    public void SPEC_TAL_003_6_1_punto_2_estados_de_la_orden_que_admiten_actividades(string estadoDeOrden, string clase, bool admite) =>
        Assert.Equal(admite, Actividades.AdmiteEnOrden(estadoDeOrden, clase));

    [Fact]
    public void SPEC_TAL_003_6_1_punto_2_fila_9_solo_el_primer_trabajo_desde_autorizada_pasa_a_en_proceso()
    {
        Assert.True(Actividades.PasaAEnProceso("autorizada", "trabajo"));
        Assert.False(Actividades.PasaAEnProceso("autorizada", "diagnostico"));
        Assert.False(Actividades.PasaAEnProceso("en_espera_refaccion", "trabajo"));
        Assert.False(Actividades.PasaAEnProceso("en_proceso", "trabajo"));
    }

    [Fact]
    public void SPEC_TAL_003_6_1_punto_8_de_10_00_a_11_30_son_90_minutos_y_se_redondea_al_mas_cercano_con_la_mitad_hacia_arriba()
    {
        var d = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
        Assert.Equal(90, Actividades.MinutosReales([(d, d.AddMinutes(90))]));
        Assert.Equal(0, Actividades.MinutosReales([]));
        Assert.Equal(1, Actividades.MinutosReales([(d, d.AddSeconds(30))])); // la mitad, hacia arriba
        Assert.Equal(0, Actividades.MinutosReales([(d, d.AddSeconds(29.999))]));
        // Se suman los segundos de los tramos antes de redondear: 20 s + 20 s = 40 s → 1 minuto (no 0 + 0).
        Assert.Equal(1, Actividades.MinutosReales([(d, d.AddSeconds(20)), (d.AddHours(1), d.AddHours(1).AddSeconds(20))]));
        Assert.Equal(47, Actividades.MinutosReales([(d, d.AddMinutes(17).AddSeconds(14)), (d.AddHours(2), d.AddHours(2).AddMinutes(29).AddSeconds(31))]));
    }

    [Fact]
    public void SPEC_TAL_003_6_1_punto_4_traslape_de_tramos_con_el_abierto_hasta_ahora()
    {
        var d = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
        Assert.True(Actividades.Traslapan(d, d.AddHours(1), d.AddMinutes(30), d.AddHours(2), d.AddHours(5)));
        Assert.False(Actividades.Traslapan(d, d.AddHours(1), d.AddHours(1), d.AddHours(2), d.AddHours(5))); // tocarse no es traslape
        Assert.True(Actividades.Traslapan(d, d.AddHours(1), d.AddMinutes(50), null, d.AddHours(5))); // el abierto corre hasta ahora
        Assert.False(Actividades.Traslapan(d, d.AddHours(1), d.AddHours(3), null, d.AddHours(5)));
    }

    [Fact]
    public void SPEC_TAL_003_6_1_punto_8_terminar_el_trabajo_devuelve_todas_las_faltas_juntas()
    {
        var faltas = Actividades.FaltasParaTerminar(
            [(A, "pausada"), (B, "terminada"), (C, "cancelada")],
            [(A, "mano_obra", "autorizada", 0m), (B, "refaccion", "autorizada", 0.0001m), (C, "refaccion", "realizada", 0m)], complementarioPendiente: true);
        Assert.Equal(["actividades-abiertas", "mano-obra-sin-realizar", "refaccion-pendiente", "complementario-pendiente"], faltas.Select(f => f.Condicion));
        Assert.Equal([A], faltas[0].Actividades!);
        Assert.Equal([A], faltas[1].Lineas!);
        Assert.Equal([B], faltas[2].Lineas!);
    }

    [Fact]
    public void SPEC_TAL_003_6_1_punto_8_cumple_con_todo_terminado_realizado_o_cancelado()
    {
        Assert.Empty(Actividades.FaltasParaTerminar(
            [(A, "terminada"), (B, "cancelada"), (C, "terminada")],
            [(A, "mano_obra", "realizada", 0m), (B, "mano_obra", "cancelada", 0m), (C, "refaccion", "autorizada", 0m), (A, "concepto", "autorizada", 1m)], complementarioPendiente: false));
        Assert.Empty(Actividades.FaltasParaTerminar([], [], complementarioPendiente: false)); // todas canceladas o sin líneas: también termina
    }

    [Fact]
    public void SPEC_TAL_002_corregir_a_rechazada_con_actividad_iniciada_no_se_admite()
    {
        var con = new LineaPorCorregir(A, "autorizada", "autorizada", "rechazada", 0m, ConSustitutaViva: false, ConActividadIniciada: true);
        var sin = new LineaPorCorregir(B, "autorizada", "autorizada", "rechazada", 0m, ConSustitutaViva: false, ConActividadIniciada: false);
        var sigue = new LineaPorCorregir(C, "autorizada", "autorizada", "autorizada", 0m, ConSustitutaViva: false, ConActividadIniciada: true);
        Assert.Equal([A], CorreccionesDeAutorizacion.ConTrabajo([con, sin, sigue]));
    }

    [Fact]
    public void SPEC_TAL_003_enumerados_en_camelCase() => Assert.Equal("enCurso", Actividades.EstadoApi("en_curso"));
}
