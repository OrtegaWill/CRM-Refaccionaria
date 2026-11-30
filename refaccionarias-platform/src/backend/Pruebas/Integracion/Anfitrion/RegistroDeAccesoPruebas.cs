using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>NFR-OBS-01 (correlación en el 100 % de las peticiones) y NFR-OBS-04 (sin datos sensibles en el registro).</summary>
public sealed class RegistroDeAccesoPruebas : IDisposable
{
    private const string CategoriaAcceso = "Plataforma.Anfitrion.Sucursal.Acceso";
    private const string CategoriaArranque = "Microsoft.Hosting.Lifetime";

    private readonly FabricaAnfitrion _fabrica = new(new ModuloPrueba());

    public void Dispose() => _fabrica.Dispose();

    private async Task<(HttpResponseMessage Respuesta, IReadOnlyList<LineaRegistro> Lineas)> Pedir(
        HttpMethod metodo, string ruta, string? correlacion = null, FabricaAnfitrion? fabrica = null)
    {
        fabrica ??= _fabrica;
        using var cliente = fabrica.CreateClient();
        await EsperarArranque(fabrica);
        fabrica.Registro.Limpiar();
        using var peticion = new HttpRequestMessage(metodo, ruta);
        if (correlacion is not null)
        {
            peticion.Headers.TryAddWithoutValidation("X-Correlacion", correlacion);
        }

        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer token-que-no-debe-aparecer");
        var respuesta = await cliente.SendAsync(peticion);
        return (respuesta, LineasDeLaPeticion(fabrica.Registro.Lineas));
    }

    /// <summary>
    /// El anfitrión escribe su línea de arranque («Application started…») de forma asíncrona respecto de CreateClient:
    /// si llega después de limpiar, cae dentro de las líneas de la petición. Se espera a que el anfitrión dé el arranque
    /// por hecho y, si su nivel de registro la admite, a que la línea ya esté registrada. La garantía de fondo es el
    /// filtro de <see cref="LineasDeLaPeticion"/>; esta espera solo evita el ruido.
    /// </summary>
    private static async Task EsperarArranque(FabricaAnfitrion fabrica)
    {
        var arrancado = fabrica.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStarted;
        var limite = DateTime.UtcNow.AddSeconds(10);
        while (!arrancado.IsCancellationRequested)
        {
            Assert.True(DateTime.UtcNow < limite, "El anfitrión no terminó de arrancar en 10 s.");
            await Task.Delay(5);
        }

        var gracia = DateTime.UtcNow.AddSeconds(1);
        while (DateTime.UtcNow < gracia
            && !fabrica.Registro.Lineas.Any(l => l.Categoria == CategoriaArranque && l.Mensaje.StartsWith("Application started", StringComparison.Ordinal)))
        {
            await Task.Delay(5);
        }
    }

    /// <summary>Solo las líneas de la petición: las del registro de acceso y las del canal, que llevan el identificador de la petición (RequestId) en su ámbito.</summary>
    private static IReadOnlyList<LineaRegistro> LineasDeLaPeticion(IReadOnlyList<LineaRegistro> lineas) =>
        [.. lineas.Where(l => l.Categoria == CategoriaAcceso || l.Ambitos.Any(a => a.ContainsKey("RequestId")))];

    private static LineaRegistro Acceso(IReadOnlyList<LineaRegistro> lineas) =>
        Assert.Single(lineas, l => l.Categoria == CategoriaAcceso);

    private static void TodasLlevanCorrelacion(IReadOnlyList<LineaRegistro> lineas, string esperada)
    {
        Assert.NotEmpty(lineas);
        foreach (var linea in lineas)
        {
            Assert.True(linea.Correlacion == esperada, $"La línea [{linea.Categoria}] '{linea.Mensaje}' lleva la correlación '{linea.Correlacion}', no '{esperada}'.");
        }
    }

    [Fact]
    public async Task AC_IT001_4_una_peticion_200_deja_un_registro_de_acceso_con_correlacion_y_todas_las_lineas_la_llevan()
    {
        var (respuesta, lineas) = await Pedir(HttpMethod.Get, "/api/v1/prueba/eco", "corr-200");
        using var _ = respuesta;

        var acceso = Acceso(lineas);
        Assert.Equal("corr-200", acceso.Correlacion);
        Assert.Equal("GET", acceso.Propiedades["Metodo"]);
        Assert.Equal("/api/v1/prueba/eco", acceso.Propiedades["Ruta"]);
        Assert.Equal(200, acceso.Propiedades["Estado"]);
        Assert.True(Convert.ToDouble(acceso.Propiedades["DuracionMs"], System.Globalization.CultureInfo.InvariantCulture) >= 0);
        TodasLlevanCorrelacion(lineas, "corr-200");
    }

    [Fact]
    public async Task AC_IT001_4_una_peticion_404_tambien_deja_registro_de_acceso_con_correlacion()
    {
        var (respuesta, lineas) = await Pedir(HttpMethod.Get, "/api/v1/no-existe", "corr-404");
        using var _ = respuesta;

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.Equal(404, Acceso(lineas).Propiedades["Estado"]);
        TodasLlevanCorrelacion(lineas, "corr-404");
    }

    [Fact]
    public async Task AC_IT001_4_una_peticion_405_deja_registro_de_acceso_con_correlacion()
    {
        var (respuesta, lineas) = await Pedir(HttpMethod.Post, "/api/v1/prueba/eco", "corr-405");
        using var _ = respuesta;

        Assert.Equal(HttpStatusCode.MethodNotAllowed, respuesta.StatusCode);
        Assert.Equal(405, Acceso(lineas).Propiedades["Estado"]);
        TodasLlevanCorrelacion(lineas, "corr-405");
    }

    [Fact]
    public async Task AC_IT001_4_una_peticion_500_registra_el_error_y_el_acceso_con_correlacion()
    {
        var (respuesta, lineas) = await Pedir(HttpMethod.Get, "/api/v1/prueba/error", "corr-500");
        using var _ = respuesta;

        Assert.Equal(500, Acceso(lineas).Propiedades["Estado"]);
        Assert.Contains(lineas, l => l.Nivel == Microsoft.Extensions.Logging.LogLevel.Error && l.Correlacion == "corr-500");
        TodasLlevanCorrelacion(lineas, "corr-500");
    }

    [Fact]
    public async Task AC_IT001_4_el_registro_lleva_el_valor_saneado_no_el_recibido()
    {
        var (respuesta, lineas) = await Pedir(HttpMethod.Get, "/api/v1/prueba/eco", "malo\"{}<script>");
        using var _ = respuesta;

        var devuelta = Assert.Single(respuesta.Headers.GetValues("X-Correlacion"));
        Assert.NotEqual("malo\"{}<script>", devuelta);
        Assert.Equal(devuelta, Acceso(lineas).Correlacion);
        TodasLlevanCorrelacion(lineas, devuelta);
        Assert.DoesNotContain(lineas, l => l.Correlacion!.Contains('<', StringComparison.Ordinal));
    }

    [Fact]
    public async Task AC_IT001_4_sin_encabezado_se_genera_una_correlacion_y_es_la_del_registro()
    {
        var (respuesta, lineas) = await Pedir(HttpMethod.Get, "/api/v1/prueba/eco");
        using var _ = respuesta;

        var devuelta = Assert.Single(respuesta.Headers.GetValues("X-Correlacion"));
        TodasLlevanCorrelacion(lineas, devuelta);
    }

    [Fact]
    public async Task AC_IT001_4_con_el_nivel_de_produccion_de_microsoft_en_warning_la_peticion_correcta_sigue_dejando_su_registro()
    {
        using var fabrica = new FabricaAnfitrion(new ModuloPrueba()).ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            ["Logging:LogLevel:Default"] = "Warning",
            ["Logging:LogLevel:Microsoft"] = "Warning",
            ["Logging:LogLevel:Microsoft.AspNetCore"] = "Warning",
        });

        var (respuesta, lineas) = await Pedir(HttpMethod.Get, "/api/v1/prueba/eco", "corr-prod", fabrica);
        using var _ = respuesta;

        Assert.Equal(200, Acceso(lineas).Propiedades["Estado"]);
        Assert.Equal("corr-prod", Acceso(lineas).Correlacion);
    }

    [Fact]
    public async Task NFR_OBS_04_el_registro_de_acceso_no_lleva_cadena_de_consulta_ni_encabezados_de_autorizacion()
    {
        var (respuesta, lineas) = await Pedir(HttpMethod.Get, "/api/v1/prueba/eco?token=valor-secreto&clave=otra", "corr-sens");
        using var _ = respuesta;

        Assert.Equal("/api/v1/prueba/eco", Acceso(lineas).Propiedades["Ruta"]);
        foreach (var linea in lineas)
        {
            var todo = linea.Mensaje + string.Join(",", linea.Propiedades.Values) + string.Join(",", linea.Ambitos.SelectMany(a => a.Values));
            Assert.DoesNotContain("valor-secreto", todo, StringComparison.Ordinal);
            Assert.DoesNotContain("token=", todo, StringComparison.Ordinal);
            Assert.DoesNotContain("token-que-no-debe-aparecer", todo, StringComparison.Ordinal);
            Assert.DoesNotContain("Bearer", todo, StringComparison.Ordinal);
        }
    }
}
