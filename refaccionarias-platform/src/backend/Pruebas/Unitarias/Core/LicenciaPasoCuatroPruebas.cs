using Plataforma.Core.Dominio.Licencias;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>
/// IT-599 (SPEC-SYN-004 §9.3 y §9.6; D2, D3 y D4): el contador monotónico de los días operados y lo que rige mientras un derecho aún no empieza.
/// Valores de prueba, no comerciales.
/// </summary>
public sealed class LicenciaPasoCuatroPruebas
{
    private static readonly Guid Org = LicenciaEmisorDePrueba.Organizacion;
    private static readonly LugarDeLicencia Lugar = new(Org, Guid.Parse("0e000000-0000-0000-0000-0000000599e1"), Guid.Parse("0e000000-0000-0000-0000-0000000599a1"));
    private static readonly UmbralesDelReloj Umbrales = new(TimeSpan.FromHours(24), 7, TimeZoneInfo.Utc);
    private static readonly DateTimeOffset Emision = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly Dictionary<string, IReadOnlyCollection<string>> SinDependencias = new(StringComparer.Ordinal);

    private static AlcanceDeDerecho EnOrg => new(NivelDeAlcance.Organizacion, Org);

    private static Derecho Pcs(int? valor, DateOnly desde, DateOnly? hasta) => new(TipoDeDerecho.Limite, "pcs", valor, EnOrg, ModalidadDeDerecho.Renta, desde, hasta, 0);

    private static Derecho Modulo(string codigo, DateOnly desde, DateOnly? hasta) => new(TipoDeDerecho.Modulo, codigo, null, EnOrg, ModalidadDeDerecho.Renta, desde, hasta, 0);

    private static Licencia Licencia(long numero, params Derecho[] derechos) => new(1, Guid.NewGuid(), numero, null, Org, Emision, Emision, derechos, string.Empty);

    [Fact]
    public void BR_IT599_D3_con_el_reloj_fijado_en_el_mismo_dia_los_dias_operados_avanzan_por_el_contador_monotonico()
    {
        var tiempo = TiempoDeLicencia.Inicial.ConHoraConfiable(Emision);
        var reloj = Emision.AddHours(1);
        for (var i = 0; i < 49; i++)
        {
            tiempo = tiempo.Leer(reloj, TimeSpan.FromHours(1), Umbrales).Tiempo;
        }

        Assert.Equal(0, tiempo.DiasOperados);
        Assert.Equal(2, tiempo.DiasEfectivos);
        Assert.Equal(new DateOnly(2026, 12, 17), tiempo.FechaEfectiva(TimeZoneInfo.Utc));
    }

    [Fact]
    public void BR_IT599_D3_el_mayor_entre_cruces_de_dia_y_horas_monotonicas_y_la_hora_confiable_lo_reinicia()
    {
        var tiempo = TiempoDeLicencia.Inicial.ConHoraConfiable(Emision);
        tiempo = tiempo.Leer(Emision, TimeSpan.Zero, Umbrales).Tiempo;
        tiempo = tiempo.Leer(Emision.AddDays(1), TimeSpan.FromHours(2), Umbrales).Tiempo;
        tiempo = tiempo.Leer(Emision.AddDays(2), TimeSpan.FromHours(2), Umbrales).Tiempo;
        Assert.Equal(2, tiempo.DiasEfectivos);

        tiempo = tiempo.Leer(Emision.AddDays(2), TimeSpan.FromHours(-5), Umbrales).Tiempo;
        Assert.Equal(TimeSpan.FromHours(4), tiempo.OperadoMonotonico);

        var renovado = tiempo.ConHoraConfiable(Emision.AddDays(3));
        Assert.Equal(TimeSpan.Zero, renovado.OperadoMonotonico);
        Assert.Equal(0, renovado.DiasEfectivos);
    }

    [Fact]
    public void BR_IT599_D3_el_salto_creible_se_mide_con_los_dias_monotonicos()
    {
        var tiempo = TiempoDeLicencia.Inicial.ConHoraConfiable(Emision);
        tiempo = tiempo.Leer(Emision, TimeSpan.FromDays(10), Umbrales).Tiempo;

        var (_, lectura) = tiempo.Leer(Emision.AddDays(15), TimeSpan.Zero, Umbrales);

        Assert.Equal(LecturaDelReloj.Normal, lectura);
    }

    [Fact]
    public void BR_IT599_D2_una_renovacion_con_desde_futuro_no_deja_el_tope_en_0_rige_el_de_la_anterior()
    {
        var hoy = new DateOnly(2027, 1, 10);
        var anterior = Licencia(7, Pcs(3, new DateOnly(2026, 12, 15), new DateOnly(2027, 1, 14)));
        var nueva = Licencia(8, Pcs(5, new DateOnly(2027, 1, 15), new DateOnly(2027, 2, 14)));

        var conAnterior = new DerechosEfectivos(nueva, 15, SinDependencias, anterior);
        var sinAnterior = new DerechosEfectivos(nueva, 15, SinDependencias);

        Assert.Equal(3, Assert.Single(conAnterior.Topes("pcs", Lugar, hoy)).Tope);
        Assert.Null(Assert.Single(sinAnterior.Topes("pcs", Lugar, hoy)).Tope);
        Assert.Equal(5, Assert.Single(conAnterior.Topes("pcs", Lugar, new DateOnly(2027, 1, 15))).Tope);
        Assert.False(conAnterior.PuedeAgregar("pcs", Lugar, hoy, _ => 3).Puede);
        Assert.True(conAnterior.PuedeAgregar("pcs", Lugar, hoy, _ => 2).Puede);
    }

    [Fact]
    public void BR_IT599_D2_un_modulo_por_iniciar_no_se_apaga_si_la_anterior_lo_daba()
    {
        var hoy = new DateOnly(2027, 1, 10);
        var futuro = new DateOnly(2027, 1, 15);
        var nueva = Licencia(8, Modulo("tal", futuro, null), Modulo("crm", futuro, null));
        var anterior = Licencia(7, Modulo("tal", new DateOnly(2026, 12, 15), null));

        var efectivos = new DerechosEfectivos(nueva, 15, SinDependencias, anterior);

        Assert.True(efectivos.ModuloContratado("tal", Lugar, hoy));
        Assert.False(efectivos.ModuloContratado("crm", Lugar, hoy));
        Assert.True(new DerechosEfectivos(nueva, 15, SinDependencias).ModuloContratado("crm", Lugar, hoy));
        Assert.Equal(EstadoDeDerecho.PorIniciar, efectivos.Estado(nueva.Derechos[0], hoy));
    }

    [Fact]
    public void BR_IT599_D4_la_revocacion_es_una_licencia_mayor_con_los_derechos_ya_vencidos_al_emitirse_y_deja_las_pcs_en_0_sin_reponer_IT685()
    {
        var hoy = new DateOnly(2027, 1, 10);
        var anterior = Licencia(7, Pcs(5, new DateOnly(2026, 12, 15), null), Modulo("tal", new DateOnly(2026, 12, 15), null));
        var emitida = new DateTimeOffset(2027, 1, 5, 10, 0, 0, TimeSpan.Zero);
        var revocacion = new Licencia(
            1, Guid.NewGuid(), 8, null, Org, emitida, emitida,
            [Pcs(5, new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 31)), Modulo("tal", new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 31))], string.Empty);

        var efectivos = new DerechosEfectivos(revocacion, 15, SinDependencias, anterior);

        // §9.6: efecto de vencida, nunca más; sin reposición (decisión del coordinador, IT-685 ciclo 1).
        var tope = Assert.Single(efectivos.Topes("pcs", Lugar, hoy));
        Assert.Equal(0, tope.Tope);
        Assert.False(tope.SoloReponer);
        Assert.False(efectivos.PuedeAgregar("pcs", Lugar, hoy, _ => 0, repone: true).Puede);
        Assert.False(efectivos.ModuloContratado("tal", Lugar, hoy));
    }
}
