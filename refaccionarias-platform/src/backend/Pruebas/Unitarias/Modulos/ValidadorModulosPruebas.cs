using Plataforma.Compartido.Modulos;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Modulos;

/// <summary>Declaración de módulos y grafo sin ciclos (arquitectura-modular §2 regla 2, NFR-MAN-01).</summary>
public class ValidadorModulosPruebas
{
    private static ModuloDeclaracion Mod(string codigo, params string[] dependencias) =>
        new(codigo, dependencias, [], []);

    [Fact]
    public void Una_declaracion_con_dependencia_circular_se_rechaza()
    {
        var ex = Assert.Throws<DeclaracionModuloInvalidaException>(
            () => ValidadorModulos.Validar([Mod("ter", "cat"), Mod("cat", "ter"), Mod("core")]));
        Assert.Contains(ex.Errores, e => e.Contains("ciclo", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Un_ciclo_largo_tambien_se_rechaza()
    {
        Assert.Throws<DeclaracionModuloInvalidaException>(
            () => ValidadorModulos.Validar([Mod("ter", "cat"), Mod("cat", "inv"), Mod("inv", "ter")]));
    }

    [Fact]
    public void Un_modulo_no_puede_depender_de_si_mismo()
    {
        Assert.Throws<DeclaracionModuloInvalidaException>(() => ValidadorModulos.Validar([Mod("ter", "ter")]));
    }

    [Fact]
    public void Una_dependencia_no_declarada_se_rechaza()
    {
        var ex = Assert.Throws<DeclaracionModuloInvalidaException>(() => ValidadorModulos.Validar([Mod("ter", "core")]));
        Assert.Contains(ex.Errores, e => e.Contains("core", StringComparison.Ordinal));
    }

    [Fact]
    public void Un_codigo_repetido_se_rechaza()
    {
        Assert.Throws<DeclaracionModuloInvalidaException>(() => ValidadorModulos.Validar([Mod("core"), Mod("core")]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Core")]
    [InlineData("co re")]
    [InlineData("1core")]
    public void El_codigo_va_en_minusculas_sin_espacios(string codigo)
    {
        Assert.Throws<DeclaracionModuloInvalidaException>(() => ValidadorModulos.Validar([Mod(codigo)]));
    }

    [Fact]
    public void Un_permiso_ajeno_al_modulo_se_rechaza()
    {
        var modulo = new ModuloDeclaracion("core", [], ["ter.tercero.editar"], []);
        Assert.Throws<DeclaracionModuloInvalidaException>(() => ValidadorModulos.Validar([modulo]));
    }

    [Fact]
    public void Una_ruta_sin_permiso_ni_marca_de_sin_sesion_se_rechaza()
    {
        var ruta = new RutaDeclarada("GET", "/x", new AccesoRuta(null, false));
        var modulo = new ModuloDeclaracion("core", [], [], [ruta]);
        Assert.Throws<DeclaracionModuloInvalidaException>(() => ValidadorModulos.Validar([modulo]));
    }

    [Fact]
    public void Una_ruta_con_permiso_no_declarado_por_el_modulo_se_rechaza()
    {
        var ruta = new RutaDeclarada("GET", "/x", AccesoRuta.ConPermiso("core.x.leer"));
        var modulo = new ModuloDeclaracion("core", [], [], [ruta]);
        Assert.Throws<DeclaracionModuloInvalidaException>(() => ValidadorModulos.Validar([modulo]));
    }

    [Fact]
    public void Un_grafo_valido_se_ordena_con_las_dependencias_primero()
    {
        var orden = ValidadorModulos.Validar(
            [Mod("pos", "ven"), Mod("ven", "ter", "cat"), Mod("cat", "core"), Mod("ter", "core"), Mod("core")])
            .Select(m => m.Codigo).ToList();

        Assert.Equal("core", orden[0]);
        Assert.True(orden.IndexOf("ven") < orden.IndexOf("pos"));
        Assert.True(orden.IndexOf("ter") < orden.IndexOf("ven"));
        Assert.True(orden.IndexOf("cat") < orden.IndexOf("ven"));
    }

    [Fact]
    public void El_orden_es_estable_entre_ejecuciones()
    {
        var uno = ValidadorModulos.Validar([Mod("ter", "core"), Mod("cat", "core"), Mod("core")]).Select(m => m.Codigo);
        var dos = ValidadorModulos.Validar([Mod("cat", "core"), Mod("core"), Mod("ter", "core")]).Select(m => m.Codigo);
        Assert.Equal(uno, dos);
    }
}
