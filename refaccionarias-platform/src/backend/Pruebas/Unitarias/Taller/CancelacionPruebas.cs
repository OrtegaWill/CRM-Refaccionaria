using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>IT-531 (OC-16): reglas puras de cancelar la orden y clasificar lo que no regresa (SPEC-TAL-001 §6 «Cancelar»; SPEC-TAL-004 §6.1 punto 9). Literales escritos aquí (L4).</summary>
public sealed class CancelacionPruebas
{
    private static readonly Guid A = Guid.Parse("00000000-0000-7000-8000-00000000000a");
    private static readonly Guid B = Guid.Parse("00000000-0000-7000-8000-00000000000b");

    [Theory]
    [InlineData("recibida", true)]
    [InlineData("en_diagnostico", true)]
    [InlineData("presupuestada", true)]
    [InlineData("autorizada", true)]
    [InlineData("en_espera_refaccion", true)]
    [InlineData("en_proceso", true)]
    [InlineData("rechazada", false)]
    [InlineData("en_control_calidad", false)]
    [InlineData("cancelada", false)]
    [InlineData("entregada", false)]
    public void Filas_19_a_21_son_los_unicos_origenes_de_cancelar(string estado, bool admite) => Assert.Equal(admite, Cancelacion.AdmiteCancelar(estado));

    [Theory]
    [InlineData("autorizada", true)]
    [InlineData("en_espera_refaccion", true)]
    [InlineData("en_proceso", true)]
    [InlineData("recibida", false)]
    [InlineData("presupuestada", false)]
    [InlineData("en_control_calidad", false)]
    public void Clasificar_solo_en_autorizada_espera_y_proceso(string estado, bool admite) => Assert.Equal(admite, Cancelacion.AdmiteClasificar(estado));

    [Fact]
    public void BR_TAL_017_sin_clasificar_es_lo_consumido_menos_lo_clasificado_por_linea()
    {
        var faltan = Cancelacion.SinClasificar([(A, "R-1", 2m, 0m), (B, "Q-1", 1m, 1m)]);
        var r = Assert.Single(faltan);
        Assert.Equal((A, "R-1", 2m, 2m), (r.LineaId, r.Codigo, r.Consumida, r.SinClasificar));
        Assert.Empty(Cancelacion.SinClasificar([(A, "R-1", 0m, 0m), (B, "Q-1", 1.5m, 1.5m)]));
    }

    [Fact]
    public void BR_TAL_021_lo_clasificado_mas_lo_pedido_no_pasa_de_lo_consumido_sumando_renglones_de_la_misma_linea()
    {
        var lineas = new Dictionary<Guid, (decimal, decimal)> { [A] = (3m, 1m), [B] = (1m, 0m) };
        Assert.Empty(Cancelacion.Exceden(lineas, [(A, 2m), (B, 1m)]));
        var excede = Assert.Single(Cancelacion.Exceden(lineas, [(A, 1m), (A, 1.0001m), (B, 1m)]));
        Assert.Equal((A, 3m, 2m, 2.0001m), (excede.LineaId, excede.Consumida, excede.Disponible, excede.Pedida));
    }

    [Fact]
    public void Trabajo_iniciado_y_no_cancelado_impide_cancelar_aunque_este_pausado_o_terminado()
    {
        Assert.True(Cancelacion.ConTrabajoIniciado([new(A, "trabajo", "pausada", true)]));
        Assert.True(Cancelacion.ConTrabajoIniciado([new(A, "retrabajo", "terminada", true)]));
        Assert.False(Cancelacion.ConTrabajoIniciado([new(A, "trabajo", "pendiente", false)]));
        Assert.False(Cancelacion.ConTrabajoIniciado([new(A, "diagnostico", "en_curso", true)]));
        Assert.False(Cancelacion.ConTrabajoIniciado([new(A, "trabajo", "cancelada", true)]));
    }

    [Fact]
    public void Validar_consumos_junta_todos_los_errores_y_admite_las_tres_clasificaciones()
    {
        Assert.Equal(["consumos"], Cancelacion.ValidarConsumos([]).Select(d => d.Campo));
        var errores = Cancelacion.ValidarConsumos([new ConsumoPorClasificar(null, 0m, "perdida", " "), new ConsumoPorClasificar(A, 1.00001m, "cargoInterno", "Se abrió")]);
        Assert.Equal(["consumos[0].lineaId", "consumos[0].cantidad", "consumos[0].clasificacion", "consumos[0].motivo", "consumos[1].cantidad"], errores.Select(d => d.Campo));
        foreach (var c in new[] { "garantia", "cortesia", "cargoInterno" })
        {
            Assert.Empty(Cancelacion.ValidarConsumos([new ConsumoPorClasificar(A, 1m, c, "Motivo")]));
        }

        Assert.Equal("cargo_interno", Cancelacion.Clasificaciones["cargoInterno"]);
        Assert.Equal("cargoInterno", Cancelacion.ClasificacionApi("cargo_interno"));
    }

    [Fact]
    public void Devolucion_con_la_orden_abierta_no_baja_de_lo_clasificado_y_solo_propuestas_y_autorizadas_se_cancelan_con_la_orden()
    {
        Assert.True(Cancelacion.DevolucionRespetaLoClasificado(3m, 1m, 2m));
        Assert.False(Cancelacion.DevolucionRespetaLoClasificado(1m, 1m, 1m));
        Assert.True(Cancelacion.SeCancelaConLaOrden("propuesta"));
        Assert.True(Cancelacion.SeCancelaConLaOrden("autorizada"));
        Assert.False(Cancelacion.SeCancelaConLaOrden("rechazada"));
        Assert.False(Cancelacion.SeCancelaConLaOrden("realizada"));
    }
}
