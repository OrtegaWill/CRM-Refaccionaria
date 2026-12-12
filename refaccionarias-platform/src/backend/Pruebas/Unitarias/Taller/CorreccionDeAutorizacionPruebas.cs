using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>IT-526 (OC-13; SPEC-TAL-002 §6.1 punto 4, «Corregir»; MC §C): qué líneas admiten otra decisión y si la orden se queda con alguna autorizada. Literales propios (L4).</summary>
public sealed class CorreccionDeAutorizacionPruebas
{
    private static readonly Guid A = Guid.Parse("01900000-0000-7000-8000-0000000001a1");
    private static readonly Guid B = Guid.Parse("01900000-0000-7000-8000-0000000001b2");
    private static readonly Guid C = Guid.Parse("01900000-0000-7000-8000-0000000001c3");

    [Theory]
    [InlineData("autorizada", "autorizada", "rechazada", 0, false, false)] // sin consumo: se rechaza
    [InlineData("autorizada", "autorizada", "rechazada", 1, false, true)] // con consumo neto: 422
    [InlineData("autorizada", "autorizada", "rechazada", -0.0001, false, true)]
    [InlineData("rechazada", "rechazada", "autorizada", 0, false, false)] // vuelve a autorizarse
    [InlineData("realizada", "autorizada", "rechazada", 0, false, true)]
    [InlineData("cancelada", "autorizada", "rechazada", 0, false, true)]
    [InlineData("autorizada", "autorizada", "rechazada", 0, true, true)] // con sustituta viva
    [InlineData("realizada", "autorizada", "autorizada", 2, false, false)] // la que no cambia nunca bloquea
    [InlineData("autorizada", "autorizada", "autorizada", 3, true, false)]
    public void SPEC_TAL_002_corregir_solo_cambia_lineas_sin_trabajo(string estado, string anterior, string nueva, double consumida, bool sustituta, bool bloquea)
    {
        var con = CorreccionesDeAutorizacion.ConTrabajo([new LineaPorCorregir(A, estado, anterior, nueva, (decimal)consumida, sustituta)]);
        Assert.Equal(bloquea ? [A] : Array.Empty<Guid>(), con);
    }

    [Fact]
    public void SPEC_TAL_002_corregir_junta_todas_las_lineas_con_trabajo()
    {
        var con = CorreccionesDeAutorizacion.ConTrabajo(
        [
            new LineaPorCorregir(A, "autorizada", "autorizada", "rechazada", 2m, false),
            new LineaPorCorregir(B, "autorizada", "autorizada", "rechazada", 0m, false),
            new LineaPorCorregir(C, "cancelada", "autorizada", "rechazada", 0m, false),
        ]);
        Assert.Equal([A, C], con);
    }

    [Fact]
    public void SPEC_TAL_002_sin_ninguna_autorizada_en_la_orden_no_se_corrige()
    {
        (Guid, string)[] orden = [(A, "autorizada"), (B, "rechazada"), (C, "cancelada")];
        Assert.False(CorreccionesDeAutorizacion.QuedaAlgunaAutorizada(orden, [A], []));
        Assert.True(CorreccionesDeAutorizacion.QuedaAlgunaAutorizada(orden, [A], [B]));
        Assert.True(CorreccionesDeAutorizacion.QuedaAlgunaAutorizada(orden, [], []));
        Assert.True(CorreccionesDeAutorizacion.QuedaAlgunaAutorizada([(A, "autorizada"), (B, "realizada")], [A], []));
        Assert.False(CorreccionesDeAutorizacion.QuedaAlgunaAutorizada([(C, "cancelada")], [], []));
    }

    [Fact]
    public void SPEC_TAL_002_el_complementario_y_la_correccion_solo_con_la_orden_autorizada_en_proceso_o_en_espera()
    {
        Assert.True(Presupuestos.AdmiteComplementario("autorizada"));
        Assert.True(Presupuestos.AdmiteComplementario("en_proceso"));
        Assert.True(Presupuestos.AdmiteComplementario("en_espera_refaccion"));
        Assert.False(Presupuestos.AdmiteComplementario("presupuestada"));
        Assert.False(Presupuestos.AdmiteComplementario("rechazada"));
        Assert.False(Presupuestos.AdmiteComplementario("en_control_calidad"));
    }
}
