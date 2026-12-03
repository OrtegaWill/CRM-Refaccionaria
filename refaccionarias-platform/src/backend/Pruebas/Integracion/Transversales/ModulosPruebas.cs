using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>Un módulo de prueba con el código de un módulo real del producto (<c>fis</c>, que aún no se construye), para probar que el canal niega sus rutas cuando se deshabilita.</summary>
internal sealed class ModuloFisDePrueba : IModulo
{
    public ModuloDeclaracion Declaracion { get; } = new("fis", ["ven"], []);

    public void RegistrarServicios(IServiceCollection servicios, IConfiguration configuracion)
    {
    }

    public void MapearRutas(IEndpointRouteBuilder grupo) => grupo.MapGet("/ping", () => Results.Ok("pong")).ConSesion();
}

/// <summary>
/// SPEC-CORE-002 §6.4 y §10 (IT-021, paso 6): habilitar y deshabilitar módulos con sus dependencias y sus procesos abiertos, y el canal
/// que niega las rutas de un módulo deshabilitado con el <c>IModulosHabilitados</c> real. BR-CORE-008.
/// </summary>
public sealed class ModulosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private async Task<(EscenarioDeSesion Escenario, string Token, ProcesosAbiertosDePrueba Procesos)> EscenarioAsync()
    {
        var procesos = new ProcesosAbiertosDePrueba("fis");
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, null, [new ModuloTransversalesPrueba(), new ModuloFisDePrueba()], s => s.AddSingleton<IProcesosAbiertos>(procesos));
        var (_, _, token) = await e.AdminCore002Async();
        return (e, token, procesos);
    }

    private static Task<RespuestaHttp> Cambiar(EscenarioDeSesion e, string token, string codigo, bool habilitar) =>
        e.PublicarAsync($"/api/v1/core/modulos/{codigo}/{(habilitar ? "habilitar" : "deshabilitar")}", token);

    private static IEnumerable<string?> Detalle(RespuestaHttp r) => r.Cuerpo.GetProperty("detalle").EnumerateArray().Select(d => d.GetProperty("campo").GetString());

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_la_lista_trae_los_catorce_modulos_con_sus_dependencias_y_core_y_syn_son_obligatorios()
    {
        var (e, token, _) = await EscenarioAsync();
        using var _e = e;

        var lista = await e.ObtenerAsync("/api/v1/core/modulos", token);

        var modulos = lista.Cuerpo.EnumerateArray().ToList();
        Assert.Equal(14, modulos.Count);
        Assert.All(modulos, m => Assert.True(m.GetProperty("habilitado").GetBoolean()));
        Assert.Equal(["core", "syn"], modulos.Where(m => m.GetProperty("obligatorio").GetBoolean()).Select(m => m.GetProperty("codigo").GetString()).Order());
        Assert.Equal(["ter", "cat", "ven"], modulos.Single(m => m.GetProperty("codigo").GetString() == "tal").GetProperty("requiere").EnumerateArray().Select(x => x.GetString()));
        foreach (var codigo in new[] { "core", "syn" })
        {
            var r = await Cambiar(e, token, codigo, habilitar: false);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("core.modulo.obligatorio", r.Codigo);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await Cambiar(e, token, "inventado", habilitar: true)).Estado);
        var (_, sinPermiso) = await e.UsuarioSinPermisosConSesionAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await Cambiar(e, sinPermiso, "tal", habilitar: false)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_no_se_deshabilita_un_modulo_que_otro_habilitado_requiere_ni_se_habilita_uno_sin_sus_dependencias()
    {
        var (e, token, _) = await EscenarioAsync();
        using var _e = e;

        var requerido = await Cambiar(e, token, "ven", habilitar: false);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, requerido.Estado);
        Assert.Equal("core.modulo.requerido_por", requerido.Codigo);
        Assert.Equal(["fis", "pos", "tal"], Detalle(requerido).Order());

        foreach (var codigo in new[] { "pos", "fis", "tal" })
        {
            Assert.Equal(HttpStatusCode.OK, (await Cambiar(e, token, codigo, habilitar: false)).Estado);
        }

        var ven = await Cambiar(e, token, "ven", habilitar: false);
        Assert.Equal(HttpStatusCode.OK, ven.Estado);
        Assert.False(ven.Cuerpo.GetProperty("habilitado").GetBoolean());

        var sinDependencia = await Cambiar(e, token, "pos", habilitar: true);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinDependencia.Estado);
        Assert.Equal("core.modulo.dependencia_faltante", sinDependencia.Codigo);
        Assert.Equal(["ven"], Detalle(sinDependencia));

        Assert.Equal(HttpStatusCode.OK, (await Cambiar(e, token, "ven", habilitar: true)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await Cambiar(e, token, "pos", habilitar: true)).Estado);
        // Repetir lo que ya está no cambia nada.
        Assert.Equal(HttpStatusCode.OK, (await Cambiar(e, token, "pos", habilitar: true)).Estado);
        var estados = (await e.ObtenerAsync("/api/v1/core/modulos", token)).Cuerpo.EnumerateArray().ToDictionary(m => m.GetProperty("codigo").GetString()!, m => m.GetProperty("habilitado").GetBoolean());
        Assert.False(estados["tal"]);
        Assert.True(estados["pos"]);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'modulo' AND accion = 'habilitar' AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.codigo')) = 'pos'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_un_modulo_con_procesos_abiertos_no_se_deshabilita_y_el_detalle_los_describe()
    {
        var (e, token, procesos) = await EscenarioAsync();
        using var _e = e;
        procesos.Descripciones.Add("Hay un seguimiento programado sin terminar");

        var abiertos = await Cambiar(e, token, "fis", habilitar: false);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, abiertos.Estado);
        Assert.Equal("core.modulo.procesos_abiertos", abiertos.Codigo);
        var detalle = abiertos.Cuerpo.GetProperty("detalle")[0];
        Assert.Equal("fis", detalle.GetProperty("campo").GetString());
        Assert.Equal("Hay un seguimiento programado sin terminar", detalle.GetProperty("mensaje").GetString());

        procesos.Descripciones.Clear();
        Assert.Equal(HttpStatusCode.OK, (await Cambiar(e, token, "fis", habilitar: false)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_el_canal_niega_las_rutas_de_un_modulo_deshabilitado_y_conserva_los_datos()
    {
        var (e, token, _) = await EscenarioAsync();
        using var _e = e;
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/fis/ping", token)).Estado);

        _ = await Cambiar(e, token, "fis", habilitar: false);

        var negada = await e.ObtenerAsync("/api/v1/fis/ping", token);
        Assert.Equal(HttpStatusCode.Forbidden, negada.Estado);
        Assert.Equal("core.modulo.deshabilitado", negada.Codigo);
        // Los demás módulos y la administración de módulos siguen: CORE no se apaga.
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/core/modulos", token)).Estado);
        Assert.Equal(1, await e.ContarAsync("core_modulo_habilitado", "modulo = 'fis' AND habilitado = 0"));

        _ = await Cambiar(e, token, "fis", habilitar: true);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/fis/ping", token)).Estado);
    }
}
