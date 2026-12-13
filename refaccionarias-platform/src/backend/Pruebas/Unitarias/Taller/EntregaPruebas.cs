using Plataforma.Taller.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Taller;

/// <summary>IT-553 (SPEC-TAL-004 §6.1 puntos 8 y 10; BR-TAL-013, BR-TAL-015; AC-TAL-20): condición de pago, líneas con garantía y vigencia. Literales escritos aquí (L4).</summary>
public sealed class EntregaPruebas
{
    private static DocumentoAlEntregar Doc(string clase, string estado = "confirmado", bool credito = false, decimal saldo = 0m) => new(Guid.NewGuid(), clase, estado, credito, saldo);

    [Fact]
    public void BR_TAL_013_condicion_de_pago_por_documentos_vigentes()
    {
        Assert.Equal(("sin_cobro", 0m), Entrega.CondicionDePago([]));
        Assert.Equal(("pagado", 0m), Entrega.CondicionDePago([Doc("principal")]));
        Assert.Equal(("credito", 0m), Entrega.CondicionDePago([Doc("principal", credito: true), Doc("complementario")]));
        Assert.Equal(("con_saldo", 350.5m), Entrega.CondicionDePago([Doc("principal", saldo: 100m), Doc("complementario", saldo: 250.5m)]));
        // Un complementario cancelado no cuenta (duda E2); el principal cancelado se rechaza antes.
        Assert.Equal(("pagado", 0m), Entrega.CondicionDePago([Doc("principal"), Doc("complementario", "cancelado", saldo: 80m)]));
        Assert.True(Entrega.PrincipalCancelado([Doc("principal", "cancelado")]));
        Assert.False(Entrega.PrincipalCancelado([Doc("principal"), Doc("complementario", "cancelado")]));
        Assert.True(Entrega.Cubierta("pagado") && Entrega.Cubierta("credito") && !Entrega.Cubierta("con_saldo") && !Entrega.Cubierta("sin_cobro"));
    }

    [Fact]
    public void BR_TAL_015_garantia_solo_en_lineas_realizadas_de_mano_de_obra_o_refaccion_cobradas_o_clasificadas()
    {
        Assert.True(Entrega.AdmiteGarantia(new LineaParaGarantia(Guid.NewGuid(), "mano_obra", "realizada", 1m, 0m)));
        Assert.True(Entrega.AdmiteGarantia(new LineaParaGarantia(Guid.NewGuid(), "refaccion", "realizada", 0m, 1m)));
        Assert.False(Entrega.AdmiteGarantia(new LineaParaGarantia(Guid.NewGuid(), "concepto", "realizada", 1m, 0m)));
        Assert.False(Entrega.AdmiteGarantia(new LineaParaGarantia(Guid.NewGuid(), "refaccion", "autorizada", 1m, 0m)));
        Assert.False(Entrega.AdmiteGarantia(new LineaParaGarantia(Guid.NewGuid(), "refaccion", "realizada", 0m, 0m)));
    }

    [Fact]
    public void AC_TAL_20_el_dia_final_cuenta_y_el_uso_se_suma_a_la_lectura_de_salida()
    {
        var v = Entrega.Vigencia(new DateOnly(2027, 1, 1), 30, 5000m, 182355m);
        Assert.Equal((new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31), 182355m, 187355m), (v.Desde, v.HastaFecha!.Value, v.UsoInicial!.Value, v.HastaUso!.Value));
        // Cruza el cambio de horario (fechas locales, sin horas): 2027-03-14 + 1 = 2027-03-15.
        Assert.Equal(new DateOnly(2027, 3, 15), Entrega.Vigencia(new DateOnly(2027, 3, 14), 1, null, null).HastaFecha);
        Assert.Null(Entrega.Vigencia(new DateOnly(2027, 1, 1), null, 100m, 10m).HastaFecha);
        _ = Assert.Throws<ArgumentException>(() => Entrega.Vigencia(new DateOnly(2027, 1, 1), null, 100m, null));
    }

    [Fact]
    public void Lo_propuesto_vacio_hace_que_cualquier_valor_capturado_sea_un_cambio()
    {
        var vacio = new GarantiaPropuesta(Entrega.DiasPropuestos(""), Entrega.UsoPropuesto(""));
        Assert.True(Entrega.DifiereDeLoPropuesto(30, null, vacio));
        var treinta = new GarantiaPropuesta(Entrega.DiasPropuestos("30"), Entrega.UsoPropuesto("5000"));
        Assert.False(Entrega.DifiereDeLoPropuesto(30, 5000m, treinta));
        Assert.True(Entrega.DifiereDeLoPropuesto(31, 5000m, treinta));
        Assert.True(Entrega.DifiereDeLoPropuesto(30, null, treinta));
        Assert.Null(Entrega.DiasPropuestos("0"));
        Assert.Null(Entrega.UsoPropuesto("-1"));
    }
}
