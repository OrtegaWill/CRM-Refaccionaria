using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>GET /api/v1/core/salud (catalogo-api §2, NFR-OBS-02). Criterios 2 y 3 de IT-001.</summary>
public sealed class SaludPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] CamposEsperados = ["baseDatos", "estado", "servidor"];

    [Fact]
    public async Task AC_IT001_2_el_servidor_arranca_contra_una_base_vacia_y_la_salud_responde_200()
    {
        using var fabrica = await CrearAnfitrionAsync();
        using var cliente = fabrica.CreateClient();

        using var respuesta = await cliente.GetAsync("/api/v1/core/salud");
        var texto = await respuesta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(texto);
        Assert.Equal("ok", json.RootElement.GetProperty("estado").GetString());
        Assert.Equal("ok", json.RootElement.GetProperty("servidor").GetString());
        Assert.Equal("ok", json.RootElement.GetProperty("baseDatos").GetString());
        Assert.Equal(CamposEsperados, json.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task AC_IT001_2_la_salud_no_pide_sesion()
    {
        using var fabrica = await CrearAnfitrionAsync();
        using var cliente = fabrica.CreateClient();
        using var respuesta = await cliente.GetAsync("/api/v1/core/salud");
        Assert.NotEqual(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task AC_IT001_3_con_la_base_caida_responde_degradado_sin_datos_internos()
    {
        using var fabrica = new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = MySqlDesechable.CadenaBaseCaida(),
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
        });
        using var cliente = fabrica.CreateClient();

        using var respuesta = await cliente.GetAsync("/api/v1/core/salud");
        var texto = await respuesta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(texto);
        Assert.Equal("degradado", json.RootElement.GetProperty("estado").GetString());
        Assert.Equal("ok", json.RootElement.GetProperty("servidor").GetString());
        Assert.Equal("no-disponible", json.RootElement.GetProperty("baseDatos").GetString());
        foreach (var prohibido in new[] { "127.0.0.1", "Server", "Password", "nadie", "no_existe", "MySql", "Exception", "   at ", "8.4" })
        {
            Assert.DoesNotContain(prohibido, texto, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task AC_IT001_3_con_la_base_arriba_la_respuesta_tampoco_expone_la_cadena_ni_la_version()
    {
        using var fabrica = await CrearAnfitrionAsync();
        using var cliente = fabrica.CreateClient();
        var texto = await cliente.GetStringAsync("/api/v1/core/salud");
        foreach (var prohibido in new[] { "Server", "Password", "pl_", "MySql", "8.4", "Port" })
        {
            Assert.DoesNotContain(prohibido, texto, StringComparison.OrdinalIgnoreCase);
        }
    }
}
