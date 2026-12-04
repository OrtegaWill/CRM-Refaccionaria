using System.Reflection;
using Plataforma.Pruebas.Arquitectura.Reglas;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// Reglas (a), (b) y (d) de NFR-MAN-01. Cada regla se corre sobre el código real (debe cumplir) y sobre un
/// caso que la viola a propósito (debe fallar). Criterio 7 de IT-001.
/// </summary>
public sealed class ReglasDeModulosPruebas
{
    private const string RaizCasos = "Plataforma.Pruebas.Arquitectura.Casos";

    private static readonly IReadOnlyList<Assembly> CodigoReal = CodigoDescubierto.Ensamblados;

    private static readonly Assembly[] Casos = [typeof(ReglasDeModulosPruebas).Assembly];

    private static ModuloDef Modulo(string nombre) => TablaDeModulos.PorNombre(nombre);

    // ---- descubrimiento: ningún módulo queda sin vigilar ----

    [Fact]
    public void Todo_proyecto_de_modulo_esta_siendo_vigilado()
    {
        var cargados = CodigoDescubierto.Ensamblados.Select(a => a.GetName().Name!);
        var noVigilados = CodigoDescubierto.NoVigilados(CodigoDescubierto.ProyectosDeModulo(), cargados);
        Assert.True(
            noVigilados.Count == 0,
            "Proyectos de módulo que las pruebas de arquitectura no ven (agréguelos como referencia de Plataforma.Pruebas.Arquitectura): "
            + string.Join(", ", noVigilados));
        Assert.NotEmpty(CodigoDescubierto.ProyectosDeModulo());
    }

    [Fact]
    public void Un_proyecto_de_modulo_que_no_llega_a_las_pruebas_se_detecta_como_no_vigilado()
    {
        var noVigilados = CodigoDescubierto.NoVigilados(
            ["Plataforma.Core.Api", "Plataforma.Terceros.Api"],
            ["Plataforma.Core.Api"]);
        Assert.Equal(["Plataforma.Terceros.Api"], noVigilados);
    }

    [Fact]
    public void Todo_proyecto_de_modulo_sigue_la_convencion_de_nombre_de_la_tabla()
    {
        Assert.Empty(FueraDeConvencionConElSimuladorFiscal(CodigoDescubierto.ProyectosDeModulo()));
    }

    /// <summary>SPEC-FIS-001 §6.1 punto 8, candado 1 (IT-072): la capa <c>Simulador</c> se admite solo en Fiscal y solo con ese nombre.</summary>
    private const string SimuladorFiscal = "Plataforma.Fiscal.Simulador";

    private static List<string> FueraDeConvencionConElSimuladorFiscal(IEnumerable<string> proyectos) =>
        [.. CodigoDescubierto.FueraDeConvencion(proyectos).Where(p => p != SimuladorFiscal)];

    [Fact]
    public void CP_FIS_candado1_la_capa_simulador_solo_se_admite_en_fiscal()
    {
        Assert.Equal(
            ["Plataforma.Ventas.Simulador", "Plataforma.Fiscal.Simuladores"],
            FueraDeConvencionConElSimuladorFiscal(["Plataforma.Fiscal.Simulador", "Plataforma.Ventas.Simulador", "Plataforma.Fiscal.Simuladores"]));
    }

    [Fact]
    public void CP_FIS_candado1_ningun_proyecto_de_modulo_usa_el_simulador()
    {
        Assert.Contains(CodigoReal, a => a.GetName().Name == SimuladorFiscal);
        var queLoUsan = CodigoReal
            .Where(a => a.GetName().Name != SimuladorFiscal && a.GetReferencedAssemblies().Any(r => r.Name == SimuladorFiscal))
            .Select(a => a.GetName().Name)
            .ToList();
        Assert.Empty(queLoUsan);
    }

    [Fact]
    public void Un_proyecto_con_nombre_fuera_de_convencion_se_detecta()
    {
        Assert.Equal(
            ["Plataforma.Inventado.Api", "Plataforma.Terceros.Cosas"],
            CodigoDescubierto.FueraDeConvencion(["Plataforma.Terceros.Api", "Plataforma.Inventado.Api", "Plataforma.Terceros.Cosas"]));
    }

    [Fact]
    public void Los_ensamblados_descubiertos_incluyen_el_nucleo_y_lo_compartido()
    {
        var nombres = CodigoDescubierto.Ensamblados.Select(a => a.GetName().Name).ToList();
        Assert.Contains("Plataforma.Compartido", nombres);
        Assert.Contains("Plataforma.Core.Api", nombres);
        Assert.DoesNotContain(nombres, n => n!.StartsWith("Plataforma.Pruebas", StringComparison.Ordinal));
    }

    // ---- la tabla ----

    [Fact]
    public void La_tabla_tiene_los_catorce_modulos_del_expediente()
    {
        Assert.Equal(
            ["core", "syn", "ter", "cat", "inv", "com", "ven", "pos", "fin", "crm", "rep", "fis", "aut", "tal"],
            TablaDeModulos.Todos.Select(m => m.Codigo));
    }

    [Fact]
    public void La_tabla_es_un_grafo_valido_sin_ciclos()
    {
        var declaraciones = TablaDeModulos.Todos.Select(m => new Plataforma.Compartido.Modulos.ModuloDeclaracion(m.Codigo, m.Dependencias, []));
        Plataforma.Compartido.Modulos.ValidadorModulos.Validar(declaraciones);
    }

    [Fact]
    public void El_nucleo_no_depende_de_nadie_y_taller_alcanza_a_core_por_transitividad()
    {
        Assert.Empty(TablaDeModulos.Permitidos(Modulo("Core")));
        Assert.Contains("core", TablaDeModulos.Permitidos(Modulo("Taller")));
        Assert.DoesNotContain("pos", TablaDeModulos.Permitidos(Modulo("Taller")));
    }

    [Fact]
    public void La_tabla_con_las_integraciones_opcionales_tampoco_tiene_ciclos()
    {
        // Una integración opcional también es una referencia de código: no puede cerrar un ciclo (arquitectura-modular §2, regla 2).
        var declaraciones = TablaDeModulos.Todos.Select(m => new Plataforma.Compartido.Modulos.ModuloDeclaracion(m.Codigo, [.. m.Dependencias, .. m.IntegracionesOpcionales], []));
        Plataforma.Compartido.Modulos.ValidadorModulos.Validar(declaraciones);
    }

    [Fact]
    public void Una_integracion_opcional_se_permite_pero_no_arrastra_las_opcionales_de_la_otra()
    {
        var permitidos = TablaDeModulos.Permitidos(Modulo("Taller"));
        Assert.Contains("inv", permitidos);
        Assert.Contains("aut", permitidos);
        Assert.DoesNotContain("fin", permitidos);
    }

    // ---- (a) solo contratos ajenos ----

    [Fact]
    public void Regla_a_el_codigo_real_cumple()
    {
        foreach (var modulo in TablaDeModulos.Todos)
        {
            var resultado = ReglasArquitectura.SoloContratosAjenos(CodigoReal, "Plataforma", modulo);
            Assert.True(resultado.Cumple, resultado.ToString());
        }
    }

    [Fact]
    public void AC_IT001_7_regla_a_una_referencia_a_una_clase_interna_de_otro_modulo_hace_fallar_la_prueba()
    {
        var resultado = ReglasArquitectura.SoloContratosAjenos(Casos, RaizCasos, Modulo("Catalogo"));
        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("ServicioQueSeSaltaElContrato", StringComparison.Ordinal));
    }

    [Fact]
    public void Regla_a_usar_el_contrato_de_otro_modulo_si_se_permite()
    {
        var resultado = ReglasArquitectura.SoloContratosAjenos(Casos, RaizCasos, Modulo("Ventas"));
        Assert.True(resultado.Cumple, resultado.ToString());
    }

    // ---- (b) solo el grafo permitido ----

    [Fact]
    public void Regla_b_el_codigo_real_cumple()
    {
        foreach (var modulo in TablaDeModulos.Todos)
        {
            var resultado = ReglasArquitectura.SoloGrafoPermitido(CodigoReal, "Plataforma", modulo);
            Assert.True(resultado.Cumple, resultado.ToString());
        }
    }

    [Fact]
    public void AC_IT001_7_regla_b_depender_de_un_modulo_fuera_del_grafo_hace_fallar_la_prueba_aunque_sea_por_su_contrato()
    {
        var resultado = ReglasArquitectura.SoloGrafoPermitido(Casos, RaizCasos, Modulo("Catalogo"));
        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("ContratoQueDependeDeTerceros", StringComparison.Ordinal));
    }

    [Fact]
    public void Regla_b_una_dependencia_del_grafo_si_se_permite()
    {
        var resultado = ReglasArquitectura.SoloGrafoPermitido(Casos, RaizCasos, Modulo("Ventas"));
        Assert.True(resultado.Cumple, resultado.ToString());
    }

    // ---- (d) capas ----

    [Fact]
    public void Regla_d_el_codigo_real_cumple()
    {
        foreach (var modulo in TablaDeModulos.Todos)
        {
            var resultado = ReglasArquitectura.CapasLimpias(CodigoReal, "Plataforma", modulo);
            Assert.True(resultado.Cumple, resultado.ToString());
        }
    }

    [Fact]
    public void AC_IT001_7_regla_d_dominio_que_usa_infraestructura_y_aplicacion_que_usa_la_api_hacen_fallar_la_prueba()
    {
        var resultado = ReglasArquitectura.CapasLimpias(Casos, RaizCasos, Modulo("Core"));
        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("EntidadQueUsaLaInfraestructura", StringComparison.Ordinal));
        Assert.Contains(resultado.Violaciones, v => v.Contains("CasoQueUsaLaApi", StringComparison.Ordinal));
    }

    // ---- las reglas no son vacías sobre el código real ----

    [Theory]
    [InlineData("Plataforma.Core.Contratos")]
    [InlineData("Plataforma.Core.Dominio")]
    [InlineData("Plataforma.Core.Aplicacion")]
    [InlineData("Plataforma.Core.Infraestructura")]
    [InlineData("Plataforma.Core.Api")]
    public void Cada_capa_real_de_core_tiene_tipos_que_vigilar(string espacio)
    {
        Assert.NotEmpty(ReglasArquitectura.TiposDe(CodigoReal, espacio));
    }

    [Fact]
    public void Las_reglas_ven_las_dependencias_reales_entre_capas()
    {
        // Control: la API de CORE sí usa su infraestructura, así que prohibírselo debe fallar. Si la herramienta
        // no viera dependencias, las reglas anteriores pasarían siempre sin vigilar nada.
        var resultado = NetArchTest.Rules.Types.InAssemblies(CodigoReal)
            .That().ResideInNamespaceStartingWith("Plataforma.Core.Api")
            .ShouldNot().HaveDependencyOn("Plataforma.Core.Infraestructura")
            .GetResult();
        Assert.False(resultado.IsSuccessful);
    }
}
