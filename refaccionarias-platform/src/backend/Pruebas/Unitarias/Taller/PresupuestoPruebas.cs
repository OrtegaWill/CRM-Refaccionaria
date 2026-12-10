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
    [InlineData("presupuestada", false, false)]
    [InlineData("autorizada", true, false)]
    [InlineData("entregada", false, false)]
    public void SPEC_TAL_002_OC_09_crea_el_principal_vacio_en_recibida_o_diagnostico(string estado, bool complementario, bool admite) =>
        Assert.Equal(admite, Presupuestos.AdmiteCrear(estado, complementario));
}
