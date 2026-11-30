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

    private static readonly Assembly[] CodigoReal =
    [
        Plataforma.Compartido.ReferenciaCompartido.Ensamblado,
        Plataforma.Core.Contratos.ReferenciaEnsamblado.Ensamblado,
        Plataforma.Core.Dominio.ReferenciaEnsamblado.Ensamblado,
        Plataforma.Core.Aplicacion.ReferenciaEnsamblado.Ensamblado,
        Plataforma.Core.Infraestructura.ReferenciaEnsamblado.Ensamblado,
        Plataforma.Core.Api.ReferenciaEnsamblado.Ensamblado,
    ];

    private static readonly Assembly[] Casos = [typeof(ReglasDeModulosPruebas).Assembly];

    private static ModuloDef Modulo(string nombre) => TablaDeModulos.PorNombre(nombre);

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
        var declaraciones = TablaDeModulos.Todos.Select(m => new Plataforma.Compartido.Modulos.ModuloDeclaracion(m.Codigo, m.Dependencias, [], []));
        Plataforma.Compartido.Modulos.ValidadorModulos.Validar(declaraciones);
    }

    [Fact]
    public void El_nucleo_no_depende_de_nadie_y_taller_alcanza_a_core_por_transitividad()
    {
        Assert.Empty(TablaDeModulos.Permitidos(Modulo("Core")));
        Assert.Contains("core", TablaDeModulos.Permitidos(Modulo("Taller")));
        Assert.DoesNotContain("inv", TablaDeModulos.Permitidos(Modulo("Taller")));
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
        var resultado = ReglasArquitectura.CapasLimpias(CodigoReal, "Plataforma", Modulo("Core"));
        Assert.True(resultado.Cumple, resultado.ToString());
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
