using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>SPEC-CORE-001 §9: una ruta sin permiso declarado hace fallar el arranque. Criterio 6 de IT-001.</summary>
public sealed class PermisoPorRutaPruebas
{
    private sealed class ModuloAjustable(
        ModuloDeclaracion declaracion,
        Action<IEndpointRouteBuilder> rutas) : IModulo
    {
        public ModuloDeclaracion Declaracion { get; } = declaracion;

        public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
        {
        }

        public void MapearRutas(IEndpointRouteBuilder grupo) => rutas(grupo);
    }

    private static void Arrancar(IModulo modulo)
    {
        using var fabrica = new FabricaAnfitrion(modulo);
        using var cliente = fabrica.CreateClient();
    }

    [Fact]
    public void AC_IT001_6_una_ruta_sin_permiso_declarado_impide_el_arranque()
    {
        var modulo = new ModuloAjustable(
            new ModuloDeclaracion("prueba", [], []),
            grupo => grupo.MapGet("/sin-declarar", () => "x"));

        var ex = Assert.ThrowsAny<Exception>(() => Arrancar(modulo));

        Assert.Contains("/api/v1/prueba/sin-declarar", ex.ToString(), StringComparison.Ordinal);
        Assert.Contains("permiso", ex.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Una_ruta_con_permiso_declarado_arranca()
    {
        var modulo = new ModuloAjustable(
            new ModuloDeclaracion("prueba", [], ["prueba.cosa.leer"]),
            grupo => grupo.MapGet("/cosa", () => "x").ConPermiso("prueba.cosa.leer"));

        Arrancar(modulo);
    }

    [Fact]
    public void Una_ruta_marcada_expresamente_sin_sesion_arranca()
    {
        var modulo = new ModuloAjustable(
            new ModuloDeclaracion("prueba", [], []),
            grupo => grupo.MapGet("/abierta", () => "x").SinSesion());

        Arrancar(modulo);
    }

    [Fact]
    public void Una_ruta_que_usa_un_permiso_que_el_modulo_no_declara_impide_el_arranque()
    {
        var modulo = new ModuloAjustable(
            new ModuloDeclaracion("prueba", [], ["prueba.cosa.leer"]),
            grupo => grupo.MapGet("/cosa", () => "x").ConPermiso("prueba.otra.cosa"));

        Assert.ThrowsAny<Exception>(() => Arrancar(modulo));
    }

    [Fact]
    public void AC_IT004_3_ya_no_existe_una_segunda_lista_de_rutas_en_la_declaracion_del_modulo()
    {
        // DEC-067. Sustituye a "una ruta cuyo acceso no coincide con la declaración del módulo", caso que solo existía
        // por la doble declaración: ahora el acceso de la ruta es el único.
        Assert.DoesNotContain(
            typeof(ModuloDeclaracion).GetProperties(),
            p => p.Name.Contains("Ruta", StringComparison.Ordinal));
    }

    [Fact]
    public void Una_ruta_con_acceso_invalido_impide_el_arranque()
    {
        var modulo = new ModuloAjustable(
            new ModuloDeclaracion("prueba", [], []),
            grupo => grupo.MapGet("/cosa", () => "x").WithMetadata(new MetadatoAcceso(new AccesoRuta(null, false))));

        Assert.ThrowsAny<Exception>(() => Arrancar(modulo));
    }

    [Fact]
    public void Una_declaracion_de_modulos_con_dependencia_circular_impide_el_arranque()
    {
        var a = new ModuloAjustable(new ModuloDeclaracion("alfa", ["beta"], []), _ => { });
        var b = new ModuloAjustable(new ModuloDeclaracion("beta", ["alfa"], []), _ => { });
        using var fabrica = new FabricaAnfitrion(a, b);

        Assert.ThrowsAny<Exception>(() => fabrica.CreateClient());
    }
}
