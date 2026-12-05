using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>Ayudas de los escenarios de plataforma (PI-PLA): apagar módulos por la API y comprobar que sus rutas quedan negadas.</summary>
internal static partial class ModulosApagados
{
    /// <summary>Deshabilita por la API, en el orden dado (primero los que dependen de otros), con un usuario que solo administra módulos.</summary>
    public static async Task DeshabilitarAsync(this EscenarioDeSesion e, params string[] codigos)
    {
        _ = await e.CrearUsuarioConRolAsync("modulos", [PermisosDeCore.ModuloHabilitar]);
        var token = await e.TokenDeAsync("modulos");
        foreach (var codigo in codigos)
        {
            var r = await e.PublicarAsync($"/api/v1/core/modulos/{codigo}/deshabilitar", token);
            Assert.True(r.Estado == HttpStatusCode.OK, codigo + " " + r.Texto);
        }
    }

    /// <summary>
    /// Todas las rutas que el anfitrión publica bajo el módulo responden 403 <c>core.modulo.deshabilitado</c>, salvo el GET de las marcadas
    /// como lectura histórica (DEC-212), que comprueban las pruebas de lectura histórica de cada módulo. Devuelve cuántas se probaron.
    /// </summary>
    public static async Task<int> ExigirRutasNegadasAsync(this EscenarioDeSesion e, string token, string modulo)
    {
        var rutas = e.Servicios.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(r => (
                Ruta: "/" + r.RoutePattern.RawText!.TrimStart('/'),
                Metodos: (r.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
                    .Where(m => !(m == "GET" && r.Metadata.GetMetadata<MetadatoLecturaHistorica>() is not null)).ToList()))
            .Where(r => r.Ruta.StartsWith($"/api/v1/{modulo}/", StringComparison.Ordinal))
            .ToList();
        var probadas = 0;
        foreach (var (ruta, metodos) in rutas)
        {
            var concreta = Parametro().Replace(ruta, "00000000-0000-7000-8000-000000000001");
            foreach (var metodo in metodos)
            {
                var r = await e.EnviarAsync(new HttpMethod(metodo), concreta, token, metodo == "GET" ? null : new { });
                Assert.True(r.Estado == HttpStatusCode.Forbidden && r.Codigo == "core.modulo.deshabilitado", $"{metodo} {concreta}: {r.Numero} {r.Texto}");
                probadas++;
            }
        }

        return probadas;
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex Parametro();
}
