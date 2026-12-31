using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>
/// IT-1210 / NFR-OBS-04 (SPEC-SYN-001 §5): con la barra codificada (<c>movil%2F…</c>) la ficha de descarga del móvil tampoco queda en ningún
/// registro. Corre sobre Kestrel real, que es quien conserva <c>%2F</c> en la ruta, y la petición viaja tal cual se escribe. Fichas ficticias.
/// </summary>
public sealed class FichaDeMovilSinRegistroPruebas : IDisposable
{
    private const string CategoriaAcceso = "Plataforma.Anfitrion.Sucursal.Acceso";
    private const string CategoriaArranque = "Microsoft.Hosting.Lifetime";
    private const string Ficha = "Zq7xFichaFicticiaDePruebaIT1210_no-es-real9";
    private const string Base = "/api/v1/syn/activacion/";

    private readonly FabricaAnfitrion _fabrica = new();

    public FichaDeMovilSinRegistroPruebas()
    {
        _fabrica.UseKestrel(0);
        _fabrica.StartServer();
    }

    public void Dispose() => _fabrica.Dispose();

    /// <summary>Envía la ruta sin que <see cref="Uri"/> la reescriba y espera a la línea de acceso, que puede salir después de la respuesta.</summary>
    private async Task<(HttpStatusCode Estado, IReadOnlyList<LineaRegistro> Lineas)> Pedir(string ruta)
    {
        using var cliente = _fabrica.CreateClient();
        var destino = new Uri(
            cliente.BaseAddress!.GetLeftPart(UriPartial.Authority) + ruta,
            new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });

        _fabrica.Registro.Limpiar();
        using var peticion = new HttpRequestMessage(HttpMethod.Get, destino);
        using var respuesta = await cliente.SendAsync(peticion);

        var limite = DateTime.UtcNow.AddSeconds(10);
        while (!_fabrica.Registro.Lineas.Any(l => l.Categoria == CategoriaAcceso))
        {
            Assert.True(DateTime.UtcNow < limite, "La línea de acceso no llegó en 10 s.");
            await Task.Delay(5);
        }

        return (respuesta.StatusCode, [.. _fabrica.Registro.Lineas.Where(l => l.Categoria != CategoriaArranque)]);
    }

    private static string Ruta(IReadOnlyList<LineaRegistro> lineas) =>
        (string)Assert.Single(lineas, l => l.Categoria == CategoriaAcceso).Propiedades["Ruta"]!;

    private static string Todo(LineaRegistro l) =>
        l.Mensaje + "|" + string.Join(",", l.Propiedades.Values) + "|" + string.Join(",", l.Ambitos.SelectMany(a => a.Values)) + "|" + l.Excepcion;

    /// <summary>Ni la ficha ni su comienzo, en ningún texto ni ámbito (<c>RequestPath</c> incluido) de ninguna línea.</summary>
    private static void SinFicha(IReadOnlyList<LineaRegistro> lineas, string ficha)
    {
        foreach (var l in lineas)
        {
            Assert.False(Todo(l).Contains(ficha[..8], StringComparison.OrdinalIgnoreCase), $"[{l.Categoria}] deja la ficha: {Todo(l)}");
        }
    }

    [Fact(Timeout = 60_000)]
    public async Task IT1210_AC_1210_1_con_la_barra_codificada_la_ficha_no_queda_en_ningun_registro()
    {
        var (estado, lineas) = await Pedir(Base + "movil%2F" + Ficha);

        Assert.Equal(HttpStatusCode.NotFound, estado);
        SinFicha(lineas, Ficha);
        Assert.Equal(Base + "movil%2F{ficha}", Ruta(lineas));
        Assert.Contains(
            lineas.Single(l => l.Categoria == CategoriaAcceso).Ambitos.SelectMany(a => a),
            a => a.Key == "RequestPath" && (string)a.Value! == Base + "movil%2F{ficha}");
    }

    [Theory(Timeout = 60_000)]
    [InlineData("movil%2f", "movil%2f")]
    [InlineData("movil/%2F", "movil/%2F")]
    [InlineData("movil%2F%2F", "movil%2F%2F")]
    [InlineData("movil%2f/", "movil%2f/")]
    [InlineData("MOVIL%2F", "MOVIL%2F")]
    [InlineData("Movil%2f", "Movil%2f")]
    // Doble codificación: el servidor la deja en %2F.
    [InlineData("movil%252F", "movil%2F")]
    public async Task IT1210_AC_1210_2_ninguna_variante_codificada_deja_la_ficha(string enviado, string registrado)
    {
        var (_, lineas) = await Pedir(Base + enviado + Ficha);

        SinFicha(lineas, Ficha);
        Assert.Equal(Base + registrado + "{ficha}", Ruta(lineas));
    }

    [Fact(Timeout = 60_000)]
    public async Task IT1210_AC_1210_2_con_todas_las_barras_del_tramo_codificadas_tampoco()
    {
        var (_, lineas) = await Pedir("/api/v1/syn%2Factivacion%2fmovil%2F" + Ficha);

        SinFicha(lineas, Ficha);
        Assert.Equal("/api/v1/syn%2Factivacion%2fmovil%2F{ficha}", Ruta(lineas));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("movilidad")]
    [InlineData("movilidad/x")]
    [InlineData("movilidad%2Fx")]
    [InlineData("movil-x/abc")]
    [InlineData("movil-x%2Fabc")]
    [InlineData("movil%2Ex")]
    [InlineData("movil")]
    [InlineData("movil/")]
    [InlineData("movil%2F")]
    [InlineData("equipo%2Fabc")]
    public async Task IT1210_AC_1210_3_lo_que_no_lleva_ficha_se_registra_tal_cual(string tramo)
    {
        var (_, lineas) = await Pedir(Base + tramo);

        // %2E es un punto: el servidor lo decodifica antes de registrar.
        Assert.Equal(Base + tramo.Replace("%2E", ".", StringComparison.Ordinal), Ruta(lineas));
    }

    [Fact(Timeout = 60_000)]
    public async Task IT1210_AC_1210_4_la_descarga_valida_sigue_en_200_y_su_ficha_no_queda_en_ningun_registro()
    {
        // Ficha de un archivo de prueba, generada al correr por la entrega real.
        var viva = _fabrica.Services.GetRequiredService<IEntregaUnica>().Depositar(new ArchivoDeEntrega([1, 2, 3], "application/octet-stream", "prueba.bin"));

        // Con la barra codificada no es la ruta de descarga: 404 y la ficha sigue viva, así que en el registro sería un secreto utilizable.
        var (codificada, antes) = await Pedir(Base + "movil%2F" + viva);
        var (valida, despues) = await Pedir(Base + "movil/" + viva);

        Assert.Equal(HttpStatusCode.NotFound, codificada);
        SinFicha(antes, viva);
        Assert.Equal(HttpStatusCode.OK, valida);
        SinFicha(despues, viva);
        Assert.Equal(Base + "movil/{ficha}", Ruta(despues));
    }
}
