using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>NFR-OBS-01 y formato de error de catalogo-api §1. Criterios de IT-001: 4 y 5.</summary>
public sealed class CorrelacionYErroresPruebas : IDisposable
{
    private readonly FabricaAnfitrion _fabrica = new(new ModuloPrueba());

    public void Dispose() => _fabrica.Dispose();

    [Fact]
    public async Task AC_IT001_4_devuelve_el_X_Correlacion_recibido()
    {
        using var cliente = _fabrica.CreateClient();
        using var peticion = new HttpRequestMessage(HttpMethod.Get, "/api/v1/prueba/eco");
        peticion.Headers.Add("X-Correlacion", "c1f0-abc");

        using var respuesta = await cliente.SendAsync(peticion);

        Assert.Equal("c1f0-abc", Assert.Single(respuesta.Headers.GetValues("X-Correlacion")));
    }

    [Fact]
    public async Task AC_IT001_4_genera_uno_nuevo_si_no_venia()
    {
        using var cliente = _fabrica.CreateClient();
        using var uno = await cliente.GetAsync("/api/v1/prueba/eco");
        using var dos = await cliente.GetAsync("/api/v1/prueba/eco");

        var a = Assert.Single(uno.Headers.GetValues("X-Correlacion"));
        var b = Assert.Single(dos.Headers.GetValues("X-Correlacion"));
        Assert.False(string.IsNullOrWhiteSpace(a));
        Assert.NotEqual(a, b);
    }

    [Fact]
    public async Task AC_IT001_4_sustituye_una_correlacion_con_caracteres_peligrosos()
    {
        using var cliente = _fabrica.CreateClient();
        using var peticion = new HttpRequestMessage(HttpMethod.Get, "/api/v1/prueba/eco");
        peticion.Headers.TryAddWithoutValidation("X-Correlacion", "malo\"{}<script>");

        using var respuesta = await cliente.SendAsync(peticion);

        var devuelta = Assert.Single(respuesta.Headers.GetValues("X-Correlacion"));
        Assert.DoesNotContain("<", devuelta, StringComparison.Ordinal);
        Assert.NotEqual("malo\"{}<script>", devuelta);
    }

    [Fact]
    public async Task AC_IT001_4_tambien_las_respuestas_de_error_y_las_rutas_inexistentes_traen_correlacion()
    {
        using var cliente = _fabrica.CreateClient();
        using var noExiste = await cliente.GetAsync("/api/v1/no-existe");
        Assert.Equal(HttpStatusCode.NotFound, noExiste.StatusCode);
        Assert.True(noExiste.Headers.Contains("X-Correlacion"));
    }

    [Fact]
    public async Task AC_IT001_5_un_error_no_controlado_responde_con_el_formato_de_error_y_sin_detalles_internos()
    {
        using var cliente = _fabrica.CreateClient();
        using var peticion = new HttpRequestMessage(HttpMethod.Get, "/api/v1/prueba/error");
        peticion.Headers.Add("X-Correlacion", "corr-500");

        using var respuesta = await cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, respuesta.StatusCode);
        Assert.Equal("application/json", respuesta.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(texto);
        var raiz = json.RootElement;
        Assert.Equal("error-interno", raiz.GetProperty("tipo").GetString());
        Assert.Equal("ERR-INTERNO", raiz.GetProperty("codigo").GetString());
        Assert.False(string.IsNullOrWhiteSpace(raiz.GetProperty("mensaje").GetString()));
        Assert.Equal(JsonValueKind.Array, raiz.GetProperty("detalle").ValueKind);
        Assert.Equal("corr-500", raiz.GetProperty("correlacion").GetString());
        Assert.DoesNotContain("secreto", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Password", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("InvalidOperationException", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", texto, StringComparison.Ordinal);
    }
}
