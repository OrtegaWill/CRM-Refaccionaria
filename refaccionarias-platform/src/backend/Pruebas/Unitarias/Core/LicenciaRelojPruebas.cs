using Plataforma.Core.Dominio.Licencias;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>IT-585 (SPEC-SYN-004 §9.3; CP-SYN-105 y 106): hora confiable, reloj atrasado y hora dudosa. Umbrales con los valores de prueba.</summary>
public sealed class LicenciaRelojPruebas
{
    private static readonly UmbralesDelReloj Umbrales = new(TimeSpan.FromHours(24), 7, TimeZoneInfo.Utc);
    private static readonly DateTimeOffset Emision = LicenciaEmisorDePrueba.Emision;
    private static readonly DateOnly FinDeRenta = new(2027, 1, 14);

    private static readonly Derecho Renta = new(
        TipoDeDerecho.Modulo, "ven", null, new AlcanceDeDerecho(NivelDeAlcance.Organizacion, LicenciaEmisorDePrueba.Organizacion),
        ModalidadDeDerecho.Renta, new DateOnly(2026, 12, 15), FinDeRenta, 0);

    private static readonly DerechosEfectivos Derechos = new(
        new Licencia(1, Guid.NewGuid(), 7, null, LicenciaEmisorDePrueba.Organizacion, Emision, Emision, [Renta], string.Empty),
        15, new Dictionary<string, IReadOnlyCollection<string>>());

    private static TiempoDeLicencia Instalada => TiempoDeLicencia.Inicial.ConHoraConfiable(Emision);

    private static EstadoDeDerecho EstadoCon(TiempoDeLicencia t) => Derechos.Estado(Renta, t.FechaEfectiva(Umbrales.Zona)!.Value);

    /// <summary>Opera una lectura al día, a mediodía, desde <paramref name="inicio"/>.</summary>
    private static (TiempoDeLicencia, LecturaDelReloj) OperarDias(TiempoDeLicencia t, DateTimeOffset inicio, int dias)
    {
        var lectura = LecturaDelReloj.Normal;
        for (var i = 0; i < dias; i++)
        {
            (t, lectura) = t.Leer(inicio.AddDays(i), Umbrales);
        }

        return (t, lectura);
    }

    [Fact]
    public void IT585_con_el_reloj_bien_la_renta_vence_al_pasar_su_fecha()
    {
        var (t, lectura) = OperarDias(Instalada, Emision.AddHours(12), 31);
        Assert.Equal(LecturaDelReloj.Normal, lectura);
        Assert.Equal(FinDeRenta, t.FechaEfectiva(Umbrales.Zona));
        Assert.Equal(EstadoDeDerecho.PorVencer, EstadoCon(t));

        (t, _) = t.Leer(Emision.AddDays(31).AddHours(12), Umbrales);
        Assert.Equal(EstadoDeDerecho.Vencido, EstadoCon(t));
    }

    [Fact]
    public void CP_SYN_105_con_el_reloj_un_ano_atras_la_renta_vence_cuando_debia()
    {
        var unAnoAtras = Emision.AddYears(-1).AddHours(12);

        var (t, lectura) = OperarDias(Instalada, unAnoAtras, 31);
        Assert.Equal(LecturaDelReloj.Atrasado, lectura);
        Assert.Equal(Emision, t.MayorHoraVista);
        Assert.Equal(EstadoDeDerecho.PorVencer, EstadoCon(t));

        (t, _) = t.Leer(unAnoAtras.AddDays(31), Umbrales);
        Assert.Equal(EstadoDeDerecho.Vencido, EstadoCon(t));
    }

    [Fact]
    public void CP_SYN_106_con_el_reloj_en_2062_y_despues_corregido_sigue_vigente()
    {
        var (t, _) = OperarDias(Instalada, Emision.AddHours(12), 3);
        var mayorAntes = t.MayorHoraVista;

        (t, var lectura) = t.Leer(new DateTimeOffset(2062, 6, 1, 12, 0, 0, TimeSpan.Zero), Umbrales);
        Assert.Equal(LecturaDelReloj.Dudoso, lectura);
        Assert.True(t.RelojDudoso);
        Assert.Equal(mayorAntes, t.MayorHoraVista);
        Assert.Equal(EstadoDeDerecho.Vigente, EstadoCon(t));

        (t, lectura) = t.Leer(Emision.AddDays(3).AddHours(12), Umbrales);
        Assert.Equal(LecturaDelReloj.Normal, lectura);
        Assert.False(t.RelojDudoso);
        Assert.Equal(EstadoDeDerecho.Vigente, EstadoCon(t));
        Assert.Equal(new DateOnly(2026, 12, 18), t.FechaEfectiva(Umbrales.Zona));
    }

    [Fact]
    public void IT585_un_salto_dentro_de_lo_creible_no_es_dudoso_y_uno_mayor_si()
    {
        var t = Instalada;
        Assert.Equal(LecturaDelReloj.Normal, t.Leer(Emision.AddDays(7), Umbrales).Lectura);
        Assert.Equal(LecturaDelReloj.Dudoso, t.Leer(Emision.AddDays(7).AddMinutes(1), Umbrales).Lectura);
    }

    [Fact]
    public void IT585_un_atraso_dentro_de_la_tolerancia_no_avisa_ni_baja_la_mayor_vista()
    {
        var (t, _) = Instalada.Leer(Emision.AddDays(2), Umbrales);
        var (t2, lectura) = t.Leer(Emision.AddDays(1), Umbrales);

        Assert.Equal(LecturaDelReloj.Normal, lectura);
        Assert.Equal(Emision.AddDays(2), t2.MayorHoraVista);
        Assert.Equal(LecturaDelReloj.Atrasado, t2.Leer(Emision.AddDays(1).AddMinutes(-1), Umbrales).Lectura);
    }

    [Fact]
    public void IT585_una_hora_confiable_nueva_reinicia_los_dias_y_una_vieja_no_cambia_nada()
    {
        var (t, _) = OperarDias(Instalada, Emision.AddHours(12), 5);
        Assert.Equal(4, t.DiasOperados);

        var nueva = t.ConHoraConfiable(Emision.AddDays(10));
        Assert.Equal(0, nueva.DiasOperados);
        Assert.Equal(Emision.AddDays(10), nueva.MayorHoraVista);
        Assert.Same(nueva, nueva.ConHoraConfiable(Emision));
    }

    [Fact]
    public void IT585_sin_ninguna_hora_no_hay_fecha_efectiva() =>
        Assert.Null(TiempoDeLicencia.Inicial.FechaEfectiva(TimeZoneInfo.Utc));
}
