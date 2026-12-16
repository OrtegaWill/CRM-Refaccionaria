using Plataforma.Core.Dominio.Licencias;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Core;

/// <summary>IT-585 (SPEC-SYN-004 §5.1, §5.2 y §7; CP-SYN-102): los modelos de venta solo con derechos y el estado de cada derecho.</summary>
public sealed class LicenciaDerechosPruebas
{
    private static readonly Guid Org = LicenciaEmisorDePrueba.Organizacion;
    private static readonly Guid Empresa = Guid.Parse("0e000000-0000-0000-0000-0000000005e1");
    private static readonly Guid SucursalA = Guid.Parse("0e000000-0000-0000-0000-0000000005a1");
    private static readonly Guid SucursalB = Guid.Parse("0e000000-0000-0000-0000-0000000005b1");
    private static readonly LugarDeLicencia EnA = new(Org, Empresa, SucursalA);
    private static readonly LugarDeLicencia EnB = new(Org, Empresa, SucursalB);
    private static readonly DateOnly Hoy = new(2026, 12, 20);
    private static readonly DateOnly Inicio = new(2026, 12, 15);
    private static readonly DateOnly FinDeMes = new(2027, 1, 14);

    // Dependencias como las daría core_modulo.requiere (datos de prueba).
    private static readonly Dictionary<string, IReadOnlyCollection<string>> Requiere = new(StringComparer.Ordinal)
    {
        ["tal"] = ["ven", "inv"],
        ["ven"] = ["cat", "ter"],
        ["inv"] = ["cat"],
    };

    private static AlcanceDeDerecho EnOrg => new(NivelDeAlcance.Organizacion, Org);

    private static AlcanceDeDerecho De(Guid sucursal) => new(NivelDeAlcance.Sucursal, sucursal);

    private static Derecho Limite(string codigo, int? valor, AlcanceDeDerecho alcance, DateOnly? hasta = null, ModalidadDeDerecho modalidad = ModalidadDeDerecho.Renta, int gracia = 0) =>
        new(TipoDeDerecho.Limite, codigo, valor, alcance, modalidad, Inicio, hasta, gracia);

    private static Derecho Modulo(string codigo, ModalidadDeDerecho modalidad, DateOnly? hasta = null, int gracia = 0) =>
        new(TipoDeDerecho.Modulo, codigo, null, EnOrg, modalidad, Inicio, hasta, gracia);

    private static DerechosEfectivos Con(params Derecho[] derechos) =>
        new(new Licencia(1, Guid.NewGuid(), 7, null, Org, LicenciaEmisorDePrueba.Emision, LicenciaEmisorDePrueba.Emision, derechos, string.Empty), 15, Requiere);

    [Fact]
    public void CP_SYN_102_por_sucursal_en_renta_mensual()
    {
        var d = Con(Limite("sucursales", 1, EnOrg, FinDeMes));

        Assert.True(d.PuedeAgregar("sucursales", EnA, Hoy, _ => 0).Puede);
        var no = d.PuedeAgregar("sucursales", EnA, Hoy, _ => 1);
        Assert.Equal(new DecisionDeTope(false, EnOrg, 1, 1), no);
    }

    [Fact]
    public void CP_SYN_102_por_pc_cada_sucursal_con_su_tope_y_lo_no_mencionado_no_se_limita()
    {
        var d = Con(Limite("pcs", 5, De(SucursalA)));

        Assert.Equal([new TopeAplicable(De(SucursalA), 5)], d.Topes("pcs", EnA, Hoy));
        Assert.False(d.PuedeAgregar("pcs", EnA, Hoy, _ => 5).Puede);
        Assert.True(d.PuedeAgregar("pcs", EnA, Hoy, _ => 4).Puede);
        Assert.Empty(d.Topes("pcs", EnB, Hoy));
        Assert.True(d.PuedeAgregar("usuarios", EnA, Hoy, _ => 1000).Puede);
    }

    [Fact]
    public void CP_SYN_102_por_usuario_en_la_organizacion()
    {
        var d = Con(Limite("usuarios", 10, EnOrg));

        Assert.True(d.PuedeAgregar("usuarios", EnB, Hoy, _ => 9).Puede);
        Assert.False(d.PuedeAgregar("usuarios", EnB, Hoy, _ => 10).Puede);
        Assert.True(d.PuedeAgregar("pcs", EnB, Hoy, _ => 99).Puede);
    }

    [Fact]
    public void CP_SYN_102_por_modulos_con_sus_dependencias_obligatorias()
    {
        var d = Con(Modulo("tal", ModalidadDeDerecho.Renta, FinDeMes));

        Assert.Equal(new HashSet<string> { "tal", "ven", "inv", "cat", "ter" }, d.ModulosContratados(EnA, Hoy));
        Assert.False(d.ModuloContratado("com", EnA, Hoy));
        Assert.True(d.ModuloContratado("ter", EnA, Hoy));
    }

    [Fact]
    public void CP_SYN_102_pago_unico_con_un_ano_de_actualizaciones()
    {
        var actualizaciones = new Derecho(TipoDeDerecho.Servicio, "actualizaciones", null, EnOrg, ModalidadDeDerecho.PagoUnico, Inicio, new DateOnly(2027, 12, 14), 0);
        var d = Con(Modulo("ven", ModalidadDeDerecho.PagoUnico), actualizaciones);
        var dentroDeDiezAnos = new DateOnly(2036, 12, 20);

        Assert.True(d.ModuloContratado("ven", EnA, dentroDeDiezAnos));
        Assert.Equal(EstadoDeDerecho.Vigente, d.Estado(actualizaciones, Hoy));
        Assert.Equal(EstadoDeDerecho.Vencido, d.Estado(actualizaciones, new DateOnly(2027, 12, 15)));
    }

    [Fact]
    public void CP_SYN_102_prueba_de_todo_vence_y_deja_de_habilitar_modulos()
    {
        var d = Con(Modulo("ven", ModalidadDeDerecho.Prueba, FinDeMes), Modulo("inv", ModalidadDeDerecho.Prueba, FinDeMes));

        Assert.True(d.ModuloContratado("inv", EnA, FinDeMes));
        Assert.False(d.ModuloContratado("inv", EnA, FinDeMes.AddDays(1)));
        Assert.Empty(d.ModulosContratados(EnA, FinDeMes.AddDays(1)));
    }

    [Fact]
    public void CP_SYN_102_combinado_suma_topes_del_mismo_codigo_y_alcance_y_cumple_todos_los_alcances()
    {
        var d = Con(
            Limite("sucursales", 1, EnOrg, FinDeMes),
            Modulo("tal", ModalidadDeDerecho.PagoUnico),
            Limite("pcs", 5, De(SucursalA), FinDeMes),
            Limite("pcs", 2, De(SucursalA), modalidad: ModalidadDeDerecho.PagoUnico),
            Limite("pcs", 8, EnOrg));

        Assert.Equal([new TopeAplicable(EnOrg, 8), new TopeAplicable(De(SucursalA), 7)], d.Topes("pcs", EnA, Hoy));
        Assert.True(d.PuedeAgregar("pcs", EnA, Hoy, a => a.Nivel == NivelDeAlcance.Sucursal ? 6 : 7).Puede);
        Assert.Equal(new DecisionDeTope(false, De(SucursalA), 7, 7), d.PuedeAgregar("pcs", EnA, Hoy, a => a.Nivel == NivelDeAlcance.Sucursal ? 7 : 7));
        Assert.Equal(new DecisionDeTope(false, EnOrg, 8, 8), d.PuedeAgregar("pcs", EnA, Hoy, a => a.Nivel == NivelDeAlcance.Sucursal ? 3 : 8));
        Assert.True(d.ModuloContratado("ven", EnA, Hoy));
    }

    [Fact]
    public void IT585_un_tope_nulo_gana_y_un_alcance_vencido_queda_en_cero_salvo_lo_activo()
    {
        var sinTope = Con(Limite("pcs", 5, EnOrg), Limite("pcs", null, EnOrg));
        Assert.Equal([new TopeAplicable(EnOrg, null)], sinTope.Topes("pcs", EnA, Hoy));
        Assert.True(sinTope.PuedeAgregar("pcs", EnA, Hoy, _ => 10_000).Puede);

        var vencida = Con(Limite("pcs", 5, De(SucursalA), FinDeMes), Limite("pcs", 2, De(SucursalA), modalidad: ModalidadDeDerecho.PagoUnico));
        var despues = FinDeMes.AddDays(1);
        Assert.Equal([new TopeAplicable(De(SucursalA), 2)], vencida.Topes("pcs", EnA, despues));

        var todoVencido = Con(Limite("usuarios", 5, De(SucursalA), FinDeMes), Limite("sucursales", 4, EnOrg, FinDeMes));
        Assert.Equal(new DecisionDeTope(false, De(SucursalA), 0, 3), todoVencido.PuedeAgregar("usuarios", EnA, despues, _ => 3));
        Assert.Equal(new DecisionDeTope(false, EnOrg, 0, 0), todoVencido.PuedeAgregar("sucursales", EnA, despues, _ => 0));
    }

    [Fact]
    public void CP_SYN_101_IT685_D1_un_tope_de_pcs_vencido_solo_deja_reponer_una_revocada_sin_pasar_su_suma()
    {
        // La licencia se emitió antes de que vencieran: es una renta que venció, no una revocación.
        var vencido = Con(Limite("pcs", 5, De(SucursalA), FinDeMes), Limite("pcs", 2, De(SucursalA), FinDeMes, gracia: 3));
        var despues = FinDeMes.AddDays(10);

        Assert.Equal([new TopeAplicable(De(SucursalA), 7, SoloReponer: true)], vencido.Topes("pcs", EnA, despues));
        Assert.Equal(new DecisionDeTope(false, De(SucursalA), 7, 6, SoloReponer: true), vencido.PuedeAgregar("pcs", EnA, despues, _ => 6));
        Assert.True(vencido.PuedeAgregar("pcs", EnA, despues, _ => 6, repone: true).Puede);
        Assert.Equal(new DecisionDeTope(false, De(SucursalA), 7, 7, SoloReponer: true), vencido.PuedeAgregar("pcs", EnA, despues, _ => 7, repone: true));

        // En gracia sigue siendo activo: la suma de los activos, como siempre, y se puede crecer hasta ella.
        Assert.Equal([new TopeAplicable(De(SucursalA), 2)], vencido.Topes("pcs", EnA, FinDeMes.AddDays(2)));
        Assert.True(vencido.PuedeAgregar("pcs", EnA, FinDeMes.AddDays(2), _ => 1).Puede);
    }

    [Fact]
    public void IT685_un_alcance_que_no_se_cuenta_o_donde_ya_cuenta_no_limita()
    {
        var d = Con(Limite("usuarios", 1, EnOrg), Limite("usuarios", 1, De(SucursalA)));

        Assert.Equal(new DecisionDeTope(false, EnOrg, 1, 1), d.PuedeAgregar("usuarios", EnA, Hoy, _ => 1));
        Assert.Equal(new DecisionDeTope(false, De(SucursalA), 1, 1), d.PuedeAgregar("usuarios", EnA, Hoy, a => a.Nivel == NivelDeAlcance.Organizacion ? null : 1));
        Assert.True(d.PuedeAgregar("usuarios", EnA, Hoy, _ => null).Puede);
    }

    [Fact]
    public void IT585_sin_licencia_no_hay_limites()
    {
        var d = new DerechosEfectivos(null, 15, Requiere);

        Assert.True(d.SinLicencia);
        Assert.True(d.PuedeAgregar("pcs", EnA, Hoy, _ => 10_000).Puede);
        Assert.True(d.ModuloContratado("tal", EnA, Hoy));
        Assert.Empty(d.Estados(Hoy));
    }

    [Theory]
    [InlineData("2026-12-14", EstadoDeDerecho.PorIniciar)]
    [InlineData("2026-12-15", EstadoDeDerecho.Vigente)]
    [InlineData("2026-12-30", EstadoDeDerecho.Vigente)]
    [InlineData("2026-12-31", EstadoDeDerecho.PorVencer)]
    [InlineData("2027-01-14", EstadoDeDerecho.PorVencer)]
    [InlineData("2027-01-15", EstadoDeDerecho.EnGracia)]
    [InlineData("2027-01-17", EstadoDeDerecho.EnGracia)]
    [InlineData("2027-01-18", EstadoDeDerecho.Vencido)]
    public void IT585_estado_de_un_derecho_con_aviso_de_15_y_gracia_de_3(string fecha, EstadoDeDerecho esperado)
    {
        var derecho = Modulo("ven", ModalidadDeDerecho.Renta, FinDeMes, gracia: 3);
        var d = Con(derecho);
        var hoy = DateOnly.Parse(fecha, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(esperado, d.Estado(derecho, hoy));

        // IT-599 (D2): lo que aún no empieza rige como lo anterior; sin licencia anterior, no se limita.
        Assert.Equal(esperado is not EstadoDeDerecho.Vencido, d.ModuloContratado("ven", EnA, hoy));
    }

    [Fact]
    public void IT585_el_estado_es_de_cada_derecho()
    {
        var a = Modulo("tal", ModalidadDeDerecho.Renta, FinDeMes);
        var b = Modulo("ven", ModalidadDeDerecho.PagoUnico);
        var d = Con(a, b);

        Assert.Equal([(a, EstadoDeDerecho.Vencido), (b, EstadoDeDerecho.Vigente)], d.Estados(FinDeMes.AddDays(1)));
    }
}
