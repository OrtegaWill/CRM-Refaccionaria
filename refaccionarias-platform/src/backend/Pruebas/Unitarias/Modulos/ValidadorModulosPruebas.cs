using Plataforma.Compartido.Modulos;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Modulos;

/// <summary>Declaración de módulos y grafo sin ciclos (arquitectura-modular §2 regla 2, NFR-MAN-01).</summary>
public class ValidadorModulosPruebas
{
    private static ModuloDeclaracion Mod(string codigo, params string[] dependencias) =>
        new(codigo, dependencias, []);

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

    [Theory]
    [InlineData("ven.devolucion.autorizar_fuera_de_plazo")]
    [InlineData("pos.corte.autorizar_diferencia")]
    public void IT037_un_permiso_con_guion_bajo_dentro_de_un_segmento_es_valido(string permiso)
    {
        var modulo = new ModuloDeclaracion(permiso[..3], [], [permiso]);
        ValidadorModulos.Validar([modulo]);
    }

    [Theory]
    [InlineData("ven.cosa._accion")]
    [InlineData("ven.cosa.accion_")]
    [InlineData("ven.cosa.una__accion")]
    [InlineData("ven.cosa.Una_accion")]
    [InlineData("ven.cosa._")]
    public void IT037_un_guion_bajo_al_inicio_al_final_doble_o_con_mayusculas_se_rechaza(string permiso)
    {
        var modulo = new ModuloDeclaracion("ven", [], [permiso]);
        Assert.Throws<DeclaracionModuloInvalidaException>(() => ValidadorModulos.Validar([modulo]));
    }

    [Fact]
    public void Un_permiso_ajeno_al_modulo_se_rechaza()
    {
        var modulo = new ModuloDeclaracion("core", [], ["ter.tercero.editar"]);
        Assert.Throws<DeclaracionModuloInvalidaException>(() => ValidadorModulos.Validar([modulo]));
    }

    // DEC-067: la declaración del módulo ya no lista rutas. Los dos casos que aquí verificaban la lista de rutas
    // pasan a vigilar el acceso de la ruta (unitaria) y al verificador de arranque (integración, PermisoPorRutaPruebas).
    [Fact]
    public void Un_acceso_sin_permiso_ni_marca_de_sin_sesion_no_es_valido()
    {
        Assert.False(new AccesoRuta(null, false).EsValido);
        Assert.False(new AccesoRuta("  ", false).EsValido);
    }

    [Fact]
    public void Un_acceso_con_permiso_o_marcado_sin_sesion_es_valido_pero_no_ambos()
    {
        Assert.True(AccesoRuta.ConPermiso("core.x.leer").EsValido);
        Assert.True(AccesoRuta.SinSesionExpresa.EsValido);
        Assert.False(new AccesoRuta("core.x.leer", true).EsValido);
        Assert.True(AccesoRuta.ConSesionSola(permiteConCambioPendiente: false).EsValido);
        Assert.True(AccesoRuta.ConSesionSola(permiteConCambioPendiente: true).EsValido);
        Assert.False(new AccesoRuta("core.x.leer", false, SoloSesion: true).EsValido);
        Assert.False(new AccesoRuta(null, true, SoloSesion: true).EsValido);
        Assert.False(new AccesoRuta("core.x.leer", false, PermiteConCambioDeContrasenaPendiente: true).EsValido);
        Assert.False((AccesoRuta.SinSesionExpresa with { PermiteConCambioDeContrasenaPendiente = true }).EsValido);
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
