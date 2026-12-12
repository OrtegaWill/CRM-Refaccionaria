using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>IT-523 (OC-12; SPEC-TAL-003 §6.1 puntos 2, 4 y 5): reglas puras de solicitar, entregar, devolver y ajustar lo requerido. Literales propios (L4).</summary>
public sealed class RefaccionesPruebas
{
    [Theory]
    [InlineData("autorizada", true)]
    [InlineData("en_proceso", true)]
    [InlineData("en_espera_refaccion", true)]
    [InlineData("presupuestada", false)]
    [InlineData("en_control_calidad", false)]
    [InlineData("rechazada", false)]
    [InlineData("terminada", false)]
    public void Estados_en_que_se_solicita_entrega_y_ajusta(string estado, bool admite) => Assert.Equal(admite, Refacciones.AdmiteSurtir(estado));

    [Fact]
    public void Devolver_en_control_de_calidad_solo_sin_reposicion()
    {
        Assert.True(Refacciones.AdmiteDevolver("en_control_calidad", reponer: false));
        Assert.False(Refacciones.AdmiteDevolver("en_control_calidad", reponer: true));
        Assert.True(Refacciones.AdmiteDevolver("en_espera_refaccion", reponer: true));
        Assert.False(Refacciones.AdmiteDevolver("terminada", reponer: false));
    }

    [Fact]
    public void BR_TAL_003_solo_una_refaccion_autorizada_se_surte()
    {
        Assert.True(Refacciones.LineaSurtible("refaccion", "autorizada"));
        Assert.False(Refacciones.LineaSurtible("refaccion", "propuesta"));
        Assert.False(Refacciones.LineaSurtible("refaccion", "rechazada"));
        Assert.False(Refacciones.LineaSurtible("mano_obra", "autorizada"));
        Assert.False(Refacciones.LineaSurtible("refaccion", "realizada"));
        Assert.True(Refacciones.LineaSurtible("refaccion", "realizada", paraDevolverEnCalidad: true));
    }

    [Theory]
    [InlineData(4, 0, 0, 4, true)]
    [InlineData(4, 3, 0, 1, true)]
    [InlineData(4, 3, 0, 2, false)]
    [InlineData(4, 2, 1, 1, true)]
    [InlineData(4, 2, 1, 1.0001, false)]
    public void BR_TAL_008_lo_neto_mas_lo_no_requerido_no_pasa_de_lo_autorizado(double autorizada, double consumida, double noRequerida, double cantidad, bool cabe) =>
        Assert.Equal(cabe, Refacciones.CabeEnLoAutorizado((decimal)autorizada, (decimal)consumida, (decimal)noRequerida, (decimal)cantidad));

    [Fact]
    public void BR_TAL_009_devolvible_es_lo_que_queda_de_la_entrega()
    {
        Assert.Equal(3m, Refacciones.Devolvible(3m, 0m));
        Assert.Equal(1.5m, Refacciones.Devolvible(3m, 1.5m));
        Assert.Equal(0m, Refacciones.Devolvible(3m, 3m));
    }

    [Fact]
    public void Ajustar_lo_requerido_va_de_cero_a_autorizada_menos_consumida_y_cancela_sin_consumo()
    {
        Assert.Equal(2m, Refacciones.NoRequeridaMaxima(5m, 3m));
        Assert.Equal(0m, Refacciones.NoRequeridaMaxima(3m, 3m));
        Assert.True(Refacciones.SeCancelaAlAjustar(4m, 0m, 4m));
        Assert.False(Refacciones.SeCancelaAlAjustar(4m, 1m, 3m)); // conserva lo consumido y se cobra
        Assert.False(Refacciones.SeCancelaAlAjustar(4m, 0m, 3m));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(0d, false)]
    [InlineData(-1d, false)]
    [InlineData(1.00005d, false)]
    [InlineData(0.0001d, true)]
    [InlineData(2d, true)]
    public void Cantidad_positiva_con_cuatro_decimales(double? cantidad, bool valida) => Assert.Equal(valida, Refacciones.CantidadValida((decimal?)cantidad));

    [Fact]
    public void Devolucion_exige_motivo_condicion_reponer_y_la_danada_lleva_nota_y_no_es_vendible()
    {
        Assert.Empty(Refacciones.ValidarDevolucion("sobrante", "vendible", false, null, null));
        Assert.Empty(Refacciones.ValidarDevolucion("danada", "noVendible", true, "Se rompió al instalar", null));
        Assert.Empty(Refacciones.ValidarDevolucion("noCorresponde", "noVendible", true, null, Guid.Parse("01900000-0000-7000-8000-0000000000e5")));

        Assert.Contains(Refacciones.ValidarDevolucion("sobrante", "vendible", null, null, null), d => d.Campo == "reponer"); // sin valor por omisión
        Assert.Contains(Refacciones.ValidarDevolucion("perdida", "vendible", false, null, null), d => d.Campo == "motivo");
        Assert.Contains(Refacciones.ValidarDevolucion("no_corresponde", "vendible", false, null, null), d => d.Campo == "motivo"); // en JSON va en camelCase
        Assert.Contains(Refacciones.ValidarDevolucion("sobrante", "usada", false, null, null), d => d.Campo == "condicion");
        Assert.Contains(Refacciones.ValidarDevolucion("danada", "noVendible", true, " ", null), d => d.Campo == "nota");
        Assert.Contains(Refacciones.ValidarDevolucion("danada", "vendible", true, "Golpe", null), d => d.Campo == "condicion");
        Assert.Contains(Refacciones.ValidarDevolucion("sobrante", "vendible", false, null, Guid.Parse("01900000-0000-7000-8000-0000000000e5")), d => d.Campo == "almacenDestinoId");
        Assert.Contains(Refacciones.ValidarDevolucion("sobrante", "vendible", false, new string('x', 301), null), d => d.Campo == "nota");
    }

    [Fact]
    public void Enumerados_en_camelCase_hacia_la_api()
    {
        Assert.Equal("noCorresponde", Refacciones.MotivoApi("no_corresponde"));
        Assert.Equal("danada", Refacciones.MotivoApi("danada"));
        Assert.Equal("noVendible", Refacciones.CondicionApi("no_vendible"));
        Assert.Equal("no_corresponde", Refacciones.Motivos["noCorresponde"]);
        Assert.Equal("no_vendible", Refacciones.Condiciones["noVendible"]);
    }
}
