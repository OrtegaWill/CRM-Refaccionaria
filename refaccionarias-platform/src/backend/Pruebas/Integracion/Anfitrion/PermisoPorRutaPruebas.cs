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
            new ModuloDeclaracion("prueba", [], [], []),
            grupo => grupo.MapGet("/sin-declarar", () => "x"));

        var ex = Assert.ThrowsAny<Exception>(() => Arrancar(modulo));

        Assert.Contains("/api/v1/prueba/sin-declarar", ex.ToString(), StringComparison.Ordinal);
        Assert.Contains("permiso", ex.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Una_ruta_con_permiso_declarado_arranca()
    {
        var modulo = new ModuloAjustable(
            new ModuloDeclaracion(
                "prueba",
                [],
                ["prueba.cosa.leer"],
                [new RutaDeclarada("GET", "/cosa", AccesoRuta.ConPermiso("prueba.cosa.leer"))]),
            grupo => grupo.MapGet("/cosa", () => "x").RequierePermiso("prueba.cosa.leer"));

        Arrancar(modulo);
    }

    [Fact]
    public void Una_ruta_marcada_expresamente_sin_sesion_arranca()
    {
        var modulo = new ModuloAjustable(
            new ModuloDeclaracion("prueba", [], [], [new RutaDeclarada("GET", "/abierta", AccesoRuta.SinSesionExpresa)]),
            grupo => grupo.MapGet("/abierta", () => "x").SinSesion());

        Arrancar(modulo);
    }

    [Fact]
    public void Una_ruta_que_usa_un_permiso_que_el_modulo_no_declara_impide_el_arranque()
    {
        var modulo = new ModuloAjustable(
            new ModuloDeclaracion("prueba", [], ["prueba.cosa.leer"], []),
            grupo => grupo.MapGet("/cosa", () => "x").RequierePermiso("prueba.otra.cosa"));

        Assert.ThrowsAny<Exception>(() => Arrancar(modulo));
    }

    [Fact]
    public void Una_ruta_cuyo_acceso_no_coincide_con_la_declaracion_del_modulo_impide_el_arranque()
    {
        var modulo = new ModuloAjustable(
            new ModuloDeclaracion(
                "prueba",
                [],
                ["prueba.cosa.leer"],
                [new RutaDeclarada("GET", "/cosa", AccesoRuta.ConPermiso("prueba.cosa.leer"))]),
            grupo => grupo.MapGet("/cosa", () => "x").SinSesion());

        Assert.ThrowsAny<Exception>(() => Arrancar(modulo));
    }

    [Fact]
    public void Una_declaracion_de_modulos_con_dependencia_circular_impide_el_arranque()
    {
        var a = new ModuloAjustable(new ModuloDeclaracion("alfa", ["beta"], [], []), _ => { });
        var b = new ModuloAjustable(new ModuloDeclaracion("beta", ["alfa"], [], []), _ => { });
        using var fabrica = new FabricaAnfitrion(a, b);

        Assert.ThrowsAny<Exception>(() => fabrica.CreateClient());
    }
}
