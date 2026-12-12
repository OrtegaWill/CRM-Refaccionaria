using System.Globalization;
using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>IT-498 (OC-09): forma de hallazgos y líneas, y en qué estados nacen (SPEC-TAL-002 §6.1 punto 4). Literales propios del contrato (L4).</summary>
public sealed class PresupuestoPruebas
{
    private static readonly Guid Concepto = Guid.Parse("01900000-0000-7000-8000-000000000001");

    [Theory]
    [InlineData("en_diagnostico", true)]
    [InlineData("presupuestada", true)]
    [InlineData("autorizada", true)]
    [InlineData("en_espera_refaccion", true)]
    [InlineData("en_proceso", true)]
    [InlineData("en_control_calidad", true)]
    [InlineData("recibida", false)]
    [InlineData("rechazada", false)]
    [InlineData("terminada", false)]
    [InlineData("entregada", false)]
    [InlineData("cancelada", false)]
    public void SPEC_TAL_002_hallazgos_desde_diagnostico_hasta_calidad_sin_rechazada(string estado, bool admite) =>
        Assert.Equal(admite, Hallazgos.AdmiteEstadoDeOrden(estado));

    [Fact]
    public void SPEC_TAL_002_hallazgo_junta_todos_los_errores_de_forma()
    {
        var errores = Hallazgos.Validar(" ", "grave", "opcional");
        Assert.Equal(["descripcion", "gravedad", "clase"], errores.Select(e => e.Campo));
        Assert.Empty(Hallazgos.Validar("Balata delantera al 10 %", "alta", "necesario"));
        Assert.Single(Hallazgos.Validar(new string('x', 1001), "baja", "recomendacion"));
    }

    [Fact]
    public void BR_TAL_014_refaccion_y_concepto_no_admiten_precio_convenido()
    {
        Assert.Equal("tal.linea.precio_no_admitido", LineasDeOrden.ValidarForma("refaccion", Concepto, null, 1m, 100m, null, null)?.Codigo);
        Assert.Equal("tal.linea.precio_no_admitido", LineasDeOrden.ValidarForma("concepto", Concepto, null, 1m, 100m, null, null)?.Codigo);
        Assert.Null(LineasDeOrden.ValidarForma("refaccion", Concepto, null, 2m, null, 10m, null));
        Assert.Null(LineasDeOrden.ValidarForma("manoObra", Concepto, "Ajuste fino", 1.5m, 450m, null, 90));
    }

    [Fact]
    public void BR_TAL_014_mano_de_obra_libre_exige_descripcion_y_precio_mayor_que_cero()
    {
        var sinNada = LineasDeOrden.ValidarForma("manoObra", null, null, 1m, null, null, null);
        Assert.Equal("core.datos_invalidos", sinNada?.Codigo);
        Assert.Equal(["descripcion", "precioConvenido"], sinNada!.Detalle!.Select(d => d.Campo));
        Assert.Equal("precioConvenido", Assert.Single(LineasDeOrden.ValidarForma("manoObra", null, "Soldar soporte", 1m, 0m, null, null)!.Detalle!).Campo);
        Assert.Null(LineasDeOrden.ValidarForma("manoObra", null, "Soldar soporte", 1m, 350m, null, null));
    }

    [Fact]
    public void SPEC_TAL_002_tipo_cantidad_y_concepto_obligatorio_juntos()
    {
        var r = LineasDeOrden.ValidarForma("servicioTercero", null, null, 0m, null, 120m, -1);
        Assert.Equal(["tipo", "cantidad", "tiempoEstimadoMin", "descuentoManual"], r!.Detalle!.Select(d => d.Campo));
        Assert.Equal("conceptoId", Assert.Single(LineasDeOrden.ValidarForma("refaccion", null, null, 1m, null, null, null)!.Detalle!).Campo);
        Assert.Equal("mano_obra", LineasDeOrden.TipoGuardado("manoObra"));
        Assert.Null(LineasDeOrden.TipoGuardado("mano_obra"));
    }

    [Theory]
    [InlineData("recibida", false, true)]
    [InlineData("en_diagnostico", false, true)]
    [InlineData("en_diagnostico", true, false)]
    [InlineData("presupuestada", false, true)]
    [InlineData("rechazada", false, true)]
    [InlineData("presupuestada", true, false)]
    [InlineData("autorizada", true, true)]
    [InlineData("en_proceso", true, true)]
    [InlineData("en_espera_refaccion", true, true)]
    [InlineData("rechazada", true, false)]
    [InlineData("en_control_calidad", true, false)]
    [InlineData("autorizada", false, false)]
    [InlineData("en_proceso", false, false)]
    [InlineData("entregada", false, false)]
    public void SPEC_TAL_002_OC_10_OC_13_principal_en_recibida_diagnostico_presupuestada_o_rechazada_y_complementario_solo_con_la_orden_autorizada(string estado, bool complementario, bool admite) =>
        Assert.Equal(admite, Presupuestos.AdmiteCrear(estado, complementario));

    [Theory]
    [InlineData("450.00", null)]
    [InlineData("400.00", null)] // igual al mínimo no pide nada: «<», no «<=»
    [InlineData("399.99", "0.0025")]
    [InlineData("350.00", "12.5")]
    [InlineData("340.00", "15")]
    public void AC_TAL_15_BR_TAL_014_mano_de_obra_bajo_el_minimo_pide_el_mayor_porcentaje_por_debajo(string aplicado, string? esperado) =>
        Assert.Equal(esperado is null ? null : decimal.Parse(esperado, CultureInfo.InvariantCulture), Presupuestos.PorcentajeBajoMinimo(decimal.Parse(aplicado, CultureInfo.InvariantCulture), 400m));

    [Fact]
    public void BR_TAL_014_sin_minimo_en_CAT_no_hay_revision()
    {
        Assert.Null(Presupuestos.PorcentajeBajoMinimo(1m, null));
        Assert.Null(Presupuestos.PorcentajeBajoMinimo(1m, 0m));
    }

    [Fact]
    public void SPEC_TAL_002_la_vigencia_cuenta_hoy_como_primer_dia_y_vence_al_dia_siguiente_del_ultimo()
    {
        var hoy = new DateOnly(2026, 12, 10);
        Assert.Equal(hoy, Presupuestos.VigenteHasta(hoy, 1));
        Assert.Equal(new DateOnly(2026, 12, 24), Presupuestos.VigenteHasta(hoy, 15));
        Assert.False(Presupuestos.Vencido("enviado", new DateOnly(2026, 12, 24), new DateOnly(2026, 12, 24))); // el último día todavía vale
        Assert.True(Presupuestos.Vencido("enviado", new DateOnly(2026, 12, 24), new DateOnly(2026, 12, 25)));
        Assert.False(Presupuestos.Vencido("reemplazado", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 25))); // vencido solo un enviado
        Assert.False(Presupuestos.Vencido("borrador", null, hoy));
    }

    [Theory]
    [InlineData("15", 15)]
    [InlineData("1", 1)]
    [InlineData("365", 365)]
    [InlineData("0", null)]
    [InlineData("366", null)]
    [InlineData("", null)]
    [InlineData(" 7", null)]
    [InlineData("-3", null)]
    [InlineData("2.5", null)]
    [InlineData(null, null)]
    public void SPEC_TAL_002_la_vigencia_es_un_entero_de_1_a_365_y_sin_ella_no_se_envia(string? valor, int? dias) =>
        Assert.Equal(dias, Presupuestos.DiasDeVigencia(valor));

    [Theory]
    [InlineData("borrador", false, true)]
    [InlineData("borrador", true, true)]
    [InlineData("enviado", true, true)]
    [InlineData("enviado", false, false)] // el principal enviado se rechaza, se reemplaza o se cancela la orden
    [InlineData("autorizado", true, false)]
    [InlineData("reemplazado", false, false)]
    [InlineData("descartado", false, false)]
    public void SPEC_TAL_002_se_descarta_un_borrador_o_un_complementario_sin_respuesta(string estado, bool complementario, bool admite) =>
        Assert.Equal(admite, Presupuestos.AdmiteDescartar(estado, complementario));
}
