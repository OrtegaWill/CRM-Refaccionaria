using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>IT-538 (OC-18; SPEC-TAL-004 §6.1 puntos 3 y 5; BR-TAL-011, BR-TAL-021): las reglas puras de las condiciones de cierre y de lo que se cobra. Literales propios (L4).</summary>
public sealed class CierrePruebas
{
    private static readonly Guid Mo = Guid.CreateVersion7();
    private static readonly Guid Ref = Guid.CreateVersion7();
    private static readonly Guid Act = Guid.CreateVersion7();

    private static EntradaDeCondiciones Entrada(
        string estado = "en_control_calidad", LineaParaCierre[]? lineas = null, Guid[]? abiertas = null, Guid[]? reservas = null, string? ultima = "pasa", bool complementario = false,
        string? noVendible = null) =>
        new(estado, lineas ?? [new(Mo, "mano_obra", "realizada", 1m, 1m, 0m), new(Ref, "refaccion", "realizada", 2m, 1m, 0m)], abiertas ?? [], reservas ?? [], ultima is null ? null : 1, ultima,
            complementario, noVendible, []);

    private static string[] Fallan(EntradaDeCondiciones e) => [.. Cierre.Verificar(e).Where(c => !c.Cumple).Select(c => c.Condicion)];

    [Fact]
    public void BR_TAL_011_todas_cumplen_y_se_listan_las_siete_en_orden()
    {
        var todas = Cierre.Verificar(Entrada());
        Assert.Equal(
            ["lineas-sin-resolver", "actividades-abiertas", "reservas-vivas", "calidad-sin-aprobar", "complementario-pendiente", "consumo-sin-clasificar", "concepto-no-vendible"],
            todas.Select(c => c.Condicion));
        Assert.All(todas, c => Assert.True(c.Cumple));
    }

    [Fact]
    public void AC_TAL_11_cada_condicion_por_separado_y_varias_juntas()
    {
        Assert.Equal(["lineas-sin-resolver"], Fallan(Entrada(lineas: [new(Mo, "mano_obra", "autorizada", 1m, 0m, 0m)])));
        Assert.Equal(["lineas-sin-resolver"], Fallan(Entrada(lineas: [new(Mo, "mano_obra", "propuesta", 0m, 0m, 0m)])));
        Assert.Equal(["actividades-abiertas"], Fallan(Entrada(abiertas: [Act])));
        Assert.Equal(["reservas-vivas"], Fallan(Entrada(reservas: [Ref])));
        Assert.Equal(["calidad-sin-aprobar"], Fallan(Entrada(ultima: "no_pasa")));
        Assert.Equal(["calidad-sin-aprobar"], Fallan(Entrada(ultima: null)));
        Assert.Equal(["complementario-pendiente"], Fallan(Entrada(complementario: true)));
        Assert.Equal(["consumo-sin-clasificar"], Fallan(Entrada(lineas: [new(Ref, "refaccion", "cancelada", 2m, 1m, 0m)])));
        Assert.Equal(["concepto-no-vendible"], Fallan(Entrada(noVendible: "ven.cliente.bloqueado")));
        Assert.Equal(["actividades-abiertas", "calidad-sin-aprobar"], Fallan(Entrada(abiertas: [Act], ultima: "no_pasa")));

        var actividades = Cierre.Verificar(Entrada(abiertas: [Act])).Single(c => !c.Cumple);
        Assert.Equal([Act], actividades.Actividades!);
        Assert.Equal(1, Cierre.Verificar(Entrada(ultima: "no_pasa")).Single(c => !c.Cumple).Ronda);
    }

    [Fact]
    public void SPEC_TAL_004_6_1_punto_5_orden_rechazada_sin_calidad_y_con_el_cargo_por_diagnostico_autorizado()
    {
        var cargo = new LineaParaCierre(Mo, "concepto", "autorizada", 1m, 0m, 0m);
        var rechazada = new LineaParaCierre(Ref, "refaccion", "rechazada", 0m, 0m, 0m);
        Assert.Empty(Fallan(Entrada("rechazada", [cargo, rechazada], ultima: null)));
        Assert.True(Cierre.EntraAlDocumento("rechazada", cargo));
        Assert.False(Cierre.EntraAlDocumento("rechazada", rechazada));
        Assert.False(Cierre.EntraAlDocumento("en_control_calidad", cargo));
        Assert.Equal(["lineas-sin-resolver"], Fallan(Entrada("en_control_calidad", [cargo])));

        // Lo clasificado para cancelar cuenta: una cancelada con su consumo ya clasificado no falla.
        Assert.Empty(Fallan(Entrada(lineas: [new(Ref, "refaccion", "cancelada", 2m, 1m, 1m)])));
    }

    [Fact]
    public void SPEC_TAL_004_6_1_punto_3_refaccion_cobra_lo_consumido_menos_lo_no_cobrado_y_lo_demas_lo_autorizado()
    {
        Assert.Equal(1m, Cierre.ACobrar("refaccion", 3m, 2m, 1m));
        Assert.Equal(0m, Cierre.ACobrar("refaccion", 3m, 2m, 2m));
        Assert.Equal(2m, Cierre.ACobrar("mano_obra", 2m, 2m, 0m));
        Assert.Equal(1m, Cierre.ACobrar("concepto", 1m, 0m, 0m));
        Assert.True(Cierre.AdmiteCerrar("en_control_calidad") && Cierre.AdmiteCerrar("rechazada") && !Cierre.AdmiteCerrar("en_proceso") && !Cierre.AdmiteCerrar("lista_entrega"));
        Assert.True(Cierre.YaCerrada("lista_entrega") && Cierre.YaCerrada("entregada") && !Cierre.YaCerrada("terminada"));
    }

    [Fact]
    public void BR_TAL_021_no_cobrado_solo_en_refacciones_que_entran_y_sin_pasar_de_lo_consumido()
    {
        var lineas = new Dictionary<Guid, LineaParaCierre>
        {
            [Mo] = new(Mo, "mano_obra", "realizada", 1m, 1m, 0m),
            [Ref] = new(Ref, "refaccion", "realizada", 3m, 2m, 0.5m),
        };
        var (ajenas, _) = Cierre.ValidarNoCobrados("en_control_calidad", lineas, [new(Mo, 1m, "cortesia", "Atención"), new(Guid.CreateVersion7(), 1m, "cortesia", "Atención")]);
        Assert.Equal(["consumosNoCobrados[0].lineaId", "consumosNoCobrados[1].lineaId"], ajenas.Select(a => a.Campo));
        var (bien, sinExceso) = Cierre.ValidarNoCobrados("en_control_calidad", lineas, [new(Ref, 1.5m, "garantia", "Defecto de fábrica")]);
        Assert.Empty(bien);
        Assert.Empty(sinExceso);
        var (_, exceden) = Cierre.ValidarNoCobrados("en_control_calidad", lineas, [new(Ref, 1m, "garantia", "Defecto"), new(Ref, 0.6m, "cortesia", "Atención")]);
        Assert.Equal((Ref, 1.5m, 1.6m), (exceden.Single().LineaId, exceden.Single().Disponible, exceden.Single().Pedida));
    }

    // ---------- IT-539 (OC-18b; DEC-266) ----------

    [Fact]
    public void Fila_17_el_nuevo_cierre_solo_en_lista_entrega_con_el_documento_cancelado_y_el_complementario_antes_o_despues_de_entregar()
    {
        Assert.True(Cierre.AdmiteNuevoCierre("lista_entrega", true));
        Assert.False(Cierre.AdmiteNuevoCierre("lista_entrega", false));
        Assert.False(Cierre.AdmiteNuevoCierre("entregada", true));
        Assert.False(Cierre.AdmiteCerrar("lista_entrega"));
        Assert.True(Cierre.AdmiteComplementario("lista_entrega"));
        Assert.True(Cierre.AdmiteComplementario("entregada"));
        Assert.False(Cierre.AdmiteComplementario("en_control_calidad"));
    }

    [Fact]
    public void Fila_17_el_nuevo_cierre_no_vuelve_a_exigir_calidad_pero_si_lo_demas()
    {
        var nuevo = Entrada(estado: "lista_entrega", ultima: null) with { NuevoCierre = true };
        Assert.Empty(Fallan(nuevo));
        Assert.Equal(["calidad-sin-aprobar"], Fallan(Entrada(estado: "lista_entrega", ultima: null)));
        Assert.Equal(["concepto-no-vendible"], Fallan(nuevo with { CodigoNoVendible = "ven.cliente.bloqueado" }));
    }

    [Fact]
    public void DEC_266_el_complementario_cobra_hasta_consumida_menos_cobrada_solo_en_refacciones_realizadas()
    {
        var lineas = new Dictionary<Guid, LineaParaComplementario>
        {
            [Mo] = new(Mo, "mano_obra", "realizada", 1m, 1m),
            [Ref] = new(Ref, "refaccion", "realizada", 3m, 1m),
        };
        var (ajenas, exceden) = Cierre.ValidarComplementario(lineas, [(Ref, 2m)]);
        Assert.Empty(ajenas);
        Assert.Empty(exceden);
        var (_, demas) = Cierre.ValidarComplementario(lineas, [(Ref, 2.5m)]);
        Assert.Equal((Ref, 3m, 2m, 2.5m), (demas.Single().LineaId, demas.Single().Consumida, demas.Single().Disponible, demas.Single().Pedida));
        Assert.Equal(["lineas[0].lineaId"], Cierre.ValidarComplementario(lineas, [(Mo, 1m)]).Ajenas.Select(d => d.Campo));
        Assert.Equal(["lineas[0].lineaId"], Cierre.ValidarComplementario(lineas, [(Guid.CreateVersion7(), 1m)]).Ajenas.Select(d => d.Campo));
        Assert.Equal(["lineas[1].lineaId"], Cierre.ValidarComplementario(lineas, [(Ref, 1m), (Ref, 1m)]).Ajenas.Select(d => d.Campo));
        var cancelada = new Dictionary<Guid, LineaParaComplementario> { [Ref] = new(Ref, "refaccion", "cancelada", 1m, 0m) };
        Assert.Single(Cierre.ValidarComplementario(cancelada, [(Ref, 1m)]).Ajenas);
    }
}
