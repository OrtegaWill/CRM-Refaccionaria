using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>IT-1173 / NFR-OBS-04: la ficha de descarga del móvil (secreto de un solo uso en la ruta) no queda en ningún registro. Fichas ficticias.</summary>
public sealed class RegistroDeAccesoDeFichaPruebas : IDisposable
{
    private const string CategoriaAcceso = "Plataforma.Anfitrion.Sucursal.Acceso";
    private const string CategoriaArranque = "Microsoft.Hosting.Lifetime";
    private const string FichaA = "Zk3Qw9Lr7Tn2Xv5Bc8Md1Hp4Js6Fy0Ga_Ue-Io9Nx2R";
    private const string FichaB = "Qa1Ws2Ed3Rf4Tg5Yh6Uj7Ik8Ol9Pm0Zx_Cv-Bn1Mq2W";
    private const string Marcado = "/api/v1/syn/activacion/movil/{ficha}";

    private readonly FabricaAnfitrion _fabrica = new(new ModuloPrueba());

    public void Dispose() => _fabrica.Dispose();

    private async Task<IReadOnlyList<LineaRegistro>> Pedir(HttpMethod metodo, string ruta)
    {
        using var cliente = _fabrica.CreateClient();
        var arrancado = _fabrica.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStarted;
        var limite = DateTime.UtcNow.AddSeconds(10);
        while (!arrancado.IsCancellationRequested)
        {
            Assert.True(DateTime.UtcNow < limite, "El anfitrión no terminó de arrancar en 10 s.");
            await Task.Delay(5);
        }

        _fabrica.Registro.Limpiar();
        using var peticion = new HttpRequestMessage(metodo, ruta);
        using var respuesta = await cliente.SendAsync(peticion);
        return [.. _fabrica.Registro.Lineas.Where(l => l.Categoria != CategoriaArranque)];
    }

    private static string Ruta(IReadOnlyList<LineaRegistro> lineas) =>
        (string)Assert.Single(lineas, l => l.Categoria == CategoriaAcceso).Propiedades["Ruta"]!;

    private static string Todo(LineaRegistro l) =>
        l.Mensaje + "|" + string.Join(",", l.Propiedades.Values) + "|" + string.Join(",", l.Ambitos.SelectMany(a => a.Values)) + "|" + l.Excepcion;

    private static void SinFragmento(IReadOnlyList<LineaRegistro> lineas, string fragmento)
    {
        foreach (var l in lineas)
        {
            Assert.False(Todo(l).Contains(fragmento, StringComparison.Ordinal), $"[{l.Categoria}] {l.Mensaje} || ambitos: {string.Join(';', l.Ambitos.Select(a => string.Join(',', a.Keys)))}");
        }
    }

    [Fact(Timeout = 60_000)]
    public async Task AC_IT1173_1_la_ruta_de_acceso_lleva_el_marcador_y_ninguna_linea_lleva_la_ficha()
    {
        var lineas = await Pedir(HttpMethod.Get, "/api/v1/syn/activacion/movil/" + FichaA);

        Assert.Equal(Marcado, Ruta(lineas));
        SinFragmento(lineas, FichaA);
        SinFragmento(lineas, FichaA[..8]);
    }

    [Fact(Timeout = 60_000)]
    public async Task AC_IT1173_2_dos_fichas_distintas_dan_exactamente_la_misma_ruta()
    {
        var a = Ruta(await Pedir(HttpMethod.Get, "/api/v1/syn/activacion/movil/" + FichaA));
        var b = Ruta(await Pedir(HttpMethod.Get, "/api/v1/syn/activacion/movil/" + FichaB));

        Assert.Equal(a, b);
        Assert.Equal(Marcado, b);
    }

    [Theory(Timeout = 60_000)]
    [InlineData("/api/v1/syn/activacion/movil/" + FichaA + "/")]
    [InlineData("/api/v1/syn/activacion/movil/" + FichaA + "/extra")]
    [InlineData("/api/v1/syn/activacion/Movil/" + FichaA)]
    [InlineData("/api/v1/SYN/Activacion/MOVIL/" + FichaA)]
    public async Task AC_IT1173_3_con_barra_final_tramo_extra_o_mayusculas_la_ficha_tampoco_aparece(string ruta)
    {
        var lineas = await Pedir(HttpMethod.Get, ruta);

        Assert.Equal(Marcado, Ruta(lineas), ignoreCase: true);
        SinFragmento(lineas, FichaA);
        SinFragmento(lineas, FichaA[..8]);
    }

    [Theory(Timeout = 60_000)]
    [InlineData("GET", "/api/v1/prueba/eco")]
    [InlineData("GET", "/api/v1/no-existe")]
    [InlineData("POST", "/api/v1/syn/activacion/movil")]
    [InlineData("GET", "/api/v1/syn/activacion/equipo")]
    [InlineData("GET", "/api/v1/syn/activacion/movilidad/x")]
    [InlineData("GET", "/api/v1/syn/activacion/movil-x/abc")]
    public async Task AC_IT1173_4_las_demas_rutas_se_registran_literales(string metodo, string ruta)
    {
        var lineas = await Pedir(new HttpMethod(metodo), ruta);

        Assert.Equal(ruta, Ruta(lineas));
    }

    [Fact(Timeout = 60_000)]
    public async Task AC_IT1173_5_una_ficha_de_mas_de_200_caracteres_no_deja_ni_su_inicio()
    {
        var larga = string.Concat(Enumerable.Repeat(FichaA, 6));
        var lineas = await Pedir(HttpMethod.Get, "/api/v1/syn/activacion/movil/" + larga);

        Assert.Equal(Marcado, Ruta(lineas));
        SinFragmento(lineas, FichaA[..8]);
    }
}
