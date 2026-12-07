using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Plataforma.Anfitrion.Sucursal;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Arquitectura.Reglas;
using Plataforma.Sincronizacion.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Arquitectura;

/// <summary>
/// Regla (e), hueco 5 de SC-010 (criterio 8 de IT-018): cada módulo declara sus permisos en su <c>ModuloDeclaracion</c> y todo permiso
/// usado en una de sus rutas debe estar declarado. La regla corre sobre los módulos reales (debe cumplir) y sobre módulos que la
/// violan a propósito (debe fallar).
/// </summary>
public sealed class PermisosDeclaradosPruebas
{
    private sealed class ModuloDeRuta(ModuloDeclaracion declaracion, Action<IEndpointRouteBuilder> rutas) : IModulo
    {
        public ModuloDeclaracion Declaracion => declaracion;

        public void RegistrarServicios(Microsoft.Extensions.DependencyInjection.IServiceCollection servicios, Microsoft.Extensions.Configuration.IConfiguration configuracion)
        {
        }

        public void MapearRutas(IEndpointRouteBuilder grupo) => rutas(grupo);
    }

    private static ModuloDeRuta Modulo(string[] declarados, string? permisoDeLaRuta)
    {
        return new ModuloDeRuta(
            new ModuloDeclaracion("prueba", [], [.. declarados.Select(d => new PermisoDeclarado(d, "Permiso de prueba"))]),
            grupo =>
            {
                var ruta = grupo.MapGet("/cosa", () => "ok");
                if (permisoDeLaRuta is null)
                {
                    ruta.SinSesion();
                }
                else
                {
                    ruta.ConPermiso(permisoDeLaRuta);
                }
            });
    }

    [Fact]
    public void AC_IT018_8_los_modulos_reales_declaran_todos_los_permisos_que_usan_sus_rutas()
    {
        var resultado = ReglasArquitectura.PermisosDeRutasDeclarados(ModulosDeSucursal.Todos);

        Assert.True(resultado.Cumple, resultado.ToString());
        Assert.DoesNotContain(resultado.Violaciones, v => v.Contains("no mapeó", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT018_8_un_permiso_usado_en_una_ruta_sin_declararlo_hace_fallar_la_prueba()
    {
        var resultado = ReglasArquitectura.PermisosDeRutasDeclarados([Modulo([], "prueba.cosa.leer")]);

        Assert.False(resultado.Cumple);
        Assert.Contains(resultado.Violaciones, v => v.Contains("prueba.cosa.leer", StringComparison.Ordinal) && v.Contains("no declara", StringComparison.Ordinal));
    }

    [Fact]
    public void AC_IT018_8_un_permiso_declarado_por_otro_modulo_no_cuenta()
    {
        var resultado = ReglasArquitectura.PermisosDeRutasDeclarados([Modulo(["prueba.otra.cosa"], "prueba.cosa.leer")]);

        Assert.False(resultado.Cumple);
    }

    private static ModuloDeRuta ModuloConDependencias(string codigo, string[] dependencias, string[] declarados, string? permisoDeLaRuta)
    {
        return new ModuloDeRuta(
            new ModuloDeclaracion(codigo, dependencias, [.. declarados.Select(d => new PermisoDeclarado(d, "Permiso de prueba"))]),
            grupo =>
            {
                var ruta = grupo.MapGet("/cosa", () => "ok");
                if (permisoDeLaRuta is null)
                {
                    ruta.SinSesion();
                }
                else
                {
                    ruta.ConPermiso(permisoDeLaRuta);
                }
            });
    }

    [Fact]
    public void DEC_155_un_permiso_de_una_dependencia_obligatoria_directa_cumple()
    {
        var baseDeDatos = ModuloConDependencias("base", [], ["base.cosa.leer"], null);
        var hijo = ModuloConDependencias("hijo", ["base"], [], "base.cosa.leer");

        Assert.True(ReglasArquitectura.PermisosDeRutasDeclarados([baseDeDatos, hijo]).Cumple);
    }

    [Fact]
    public void DEC_155_un_permiso_de_un_modulo_que_no_es_dependencia_no_cumple()
    {
        var ajeno = ModuloConDependencias("ajeno", [], ["ajeno.cosa.leer"], null);
        var hijo = ModuloConDependencias("hijo", ["base"], [], "ajeno.cosa.leer");

        Assert.False(ReglasArquitectura.PermisosDeRutasDeclarados([ajeno, hijo]).Cumple);
    }

    [Fact]
    public void DEC_155_un_permiso_que_la_dependencia_no_declara_no_cumple()
    {
        var baseDeDatos = ModuloConDependencias("base", [], ["base.cosa.leer"], null);
        var hijo = ModuloConDependencias("hijo", ["base"], [], "base.cosa.borrar");

        Assert.False(ReglasArquitectura.PermisosDeRutasDeclarados([baseDeDatos, hijo]).Cumple);
    }

    [Fact]
    public void DEC_155_la_funcion_unica_solo_acepta_propios_y_de_dependencias_cargadas()
    {
        var baseDeDatos = new ModuloDeclaracion("base", [], [new PermisoDeclarado("base.cosa.leer", "x")]);
        var hijo = new ModuloDeclaracion("hijo", ["base"], [new PermisoDeclarado("hijo.cosa.leer", "x")]);

        Assert.True(PermisosUsables.PuedeUsar(hijo, "hijo.cosa.leer", [hijo]));
        Assert.True(PermisosUsables.PuedeUsar(hijo, "base.cosa.leer", [baseDeDatos, hijo]));
        Assert.False(PermisosUsables.PuedeUsar(hijo, "base.cosa.leer", [hijo]));
    }

    [Fact]
    public void AC_IT018_8_un_permiso_declarado_y_usado_cumple_y_una_ruta_sin_sesion_tambien()
    {
        Assert.True(ReglasArquitectura.PermisosDeRutasDeclarados([Modulo(["prueba.cosa.leer"], "prueba.cosa.leer")]).Cumple);
        Assert.True(ReglasArquitectura.PermisosDeRutasDeclarados([Modulo([], null)]).Cumple);
    }

    [Fact]
    public void AC_IT018_8_una_ruta_sin_acceso_declarado_hace_fallar_la_prueba()
    {
        var modulo = new ModuloDeRuta(new ModuloDeclaracion("prueba", [], []), grupo => grupo.MapGet("/cosa", () => "ok"));

        var resultado = ReglasArquitectura.PermisosDeRutasDeclarados([modulo]);

        Assert.False(resultado.Cumple);
    }

    [Fact]
    public void AC_IT018_8_la_regla_no_es_vacia_sobre_el_codigo_real_hay_rutas_y_permisos_de_syn_y_de_core()
    {
        var codigos = ModulosDeSucursal.Todos.Select(m => m.Declaracion.Codigo).ToList();

        Assert.Contains("core", codigos);
        Assert.Contains("syn", codigos);
        Assert.Contains(PermisosDeSincronizacion.DispositivoAdministrar, ModulosDeSucursal.Todos.Single(m => m.Declaracion.Codigo == "syn").Declaracion.Permisos.Select(p => p.Codigo));
    }

    [Fact]
    public void DEC_099_8_el_permiso_de_administrar_PCs_se_declara_con_exigencia_de_alcance_de_empresa_y_en_el_rol_semilla()
    {
        var permiso = DeclaracionSincronizacion.Declaracion.Permisos.Single(p => p.Codigo == "syn.dispositivo.administrar");

        Assert.True(permiso.ExigeAlcanceDeEmpresa);
        Assert.Contains("Administrador de empresa", permiso.RolesDeOrigen);
        Assert.False(permiso.AdmiteLimite);
    }
}
