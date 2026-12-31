using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>
/// IT-1293 / NFR-OBS-04 (SPEC-SYN-001 §5): la ficha de descarga del móvil se oculta por su forma, venga tras el separador que venga o sin él.
/// Corre sobre Kestrel real y la petición viaja tal cual se escribe. Las fichas son ficticias y se generan al correr.
/// </summary>
public sealed class FichaDeMovilPorFormaPruebas : IDisposable
{
    private const string CategoriaAcceso = "Plataforma.Anfitrion.Sucursal.Acceso";
    private const string CategoriaArranque = "Microsoft.Hosting.Lifetime";
    private const string CategoriaEstaticos = "Microsoft.AspNetCore.StaticFiles.StaticFileMiddleware";
    private const string Base = "/api/v1/syn/activacion/";
    private const string Marcador = "{ficha}";
    private const int LargoMaximoRuta = 200;

    private readonly FabricaAnfitrion _fabrica = new();

    public FichaDeMovilPorFormaPruebas()
    {
        _fabrica.UseKestrel(0);
        _fabrica.StartServer();
    }

    public void Dispose() => _fabrica.Dispose();

    /// <summary>La misma forma que la que emite la entrega real: 64 hexadecimales en mayúsculas.</summary>
    private static string FichaNueva() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private Task<(HttpStatusCode Estado, IReadOnlyList<LineaRegistro> Lineas)> Pedir(string ruta) => Pedir(_fabrica, ruta);

    /// <summary>Envía la ruta sin que <see cref="Uri"/> la reescriba y espera a la línea de acceso, que puede salir después de la respuesta.</summary>
    private static async Task<(HttpStatusCode Estado, IReadOnlyList<LineaRegistro> Lineas)> Pedir(FabricaAnfitrion fabrica, string ruta)
    {
        using var cliente = fabrica.CreateClient();
        var destino = new Uri(
            cliente.BaseAddress!.GetLeftPart(UriPartial.Authority) + ruta,
            new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });

        fabrica.Registro.Limpiar();
        using var peticion = new HttpRequestMessage(HttpMethod.Get, destino);
        using var respuesta = await cliente.SendAsync(peticion);

        var limite = DateTime.UtcNow.AddSeconds(10);
        while (!fabrica.Registro.Lineas.Any(l => l.Categoria == CategoriaAcceso))
        {
            Assert.True(DateTime.UtcNow < limite, "La línea de acceso no llegó en 10 s.");
            await Task.Delay(5);
        }

        return (respuesta.StatusCode, [.. fabrica.Registro.Lineas.Where(l => l.Categoria != CategoriaArranque)]);
    }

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

    /// <summary>Texto exacto de <c>Ruta</c> (ya recortada) y del ámbito <c>RequestPath</c> (entero) en la línea de acceso.</summary>
    private static void Registrado(IReadOnlyList<LineaRegistro> lineas, string ruta, string ambito)
    {
        var acceso = Assert.Single(lineas, l => l.Categoria == CategoriaAcceso);
        Assert.Equal(Recortada(ruta), (string)acceso.Propiedades["Ruta"]!);
        Assert.Equal(ambito, (string)Assert.Single(acceso.Ambitos.SelectMany(a => a), a => a.Key == "RequestPath").Value!);
    }

    private static string Recortada(string ruta) => ruta.Length > LargoMaximoRuta ? ruta[..LargoMaximoRuta] : ruta;

    [Theory(Timeout = 60_000)]
    [InlineData("movil%5C", "movil\\{ficha}", "movil%{ficha}")]
    [InlineData("movil%5c", "movil\\{ficha}", "movil%{ficha}")]
    [InlineData("movil\\", "movil\\{ficha}", "movil%{ficha}")]
    [InlineData("movil%5C/", "movil\\/{ficha}", "movil%5C/{ficha}")]
    [InlineData("movil%255C", "movil%{ficha}", "movil%{ficha}")]
    public async Task IT1293_AC_1293_1_con_la_barra_invertida_la_ficha_no_queda_en_ningun_registro(string enviado, string ruta, string ambito)
    {
        var ficha = FichaNueva();

        var (_, lineas) = await Pedir(Base + enviado + ficha);

        SinFicha(lineas, ficha);
        Registrado(lineas, Base + ruta, Base + ambito);
    }

    [Fact(Timeout = 60_000)]
    public async Task IT1293_AC_1293_1_con_la_barra_invertida_en_todo_el_tramo_tampoco()
    {
        var ficha = FichaNueva();

        var (_, lineas) = await Pedir("/api/v1/syn%5Cactivacion%5Cmovil%5C" + ficha);

        SinFicha(lineas, ficha);
        Registrado(lineas, "/api/v1/syn\\activacion\\movil\\{ficha}", "/api/v1/syn%5Cactivacion%5Cmovil%{ficha}");
    }

    [Theory(Timeout = 60_000)]
    [InlineData("movil%25252F", "movil%{ficha}", "movil%{ficha}")]
    [InlineData("movil;", "movil;{ficha}", "movil;{ficha}")]
    [InlineData("movil;/", "movil;/{ficha}", "movil;/{ficha}")]
    [InlineData("movil;x=1/", "movil;x=1/{ficha}", "movil;x=1/{ficha}")]
    [InlineData("movil%20", "movil {ficha}", "movil%{ficha}")]
    [InlineData("movil%20/", "movil /{ficha}", "movil%20/{ficha}")]
    [InlineData("movil%09/", "movil\t/{ficha}", "movil%09/{ficha}")]
    [InlineData("movil%0A", "movil\n{ficha}", "movil%{ficha}")]
    [InlineData("movil%23", "movil#{ficha}", "movil%{ficha}")]
    [InlineData("movil%3F", "movil?{ficha}", "movil%{ficha}")]
    [InlineData("movil%7C", "movil|{ficha}", "movil%{ficha}")]
    [InlineData("movil,", "movil,{ficha}", "movil,{ficha}")]
    [InlineData("movil%EF%BC%8F", "movil／{ficha}", "movil%EF%BC%{ficha}")]
    // Bytes mal formados: el servidor los deja codificados.
    [InlineData("movil%C0%AF", "movil%C0%{ficha}", "movil%C0%{ficha}")]
    [InlineData("movil./", "movil./{ficha}", "movil./{ficha}")]
    [InlineData("movil", "movil{ficha}", "movil{ficha}")]
    public async Task IT1293_AC_1293_2_ningun_otro_separador_ni_su_falta_deja_la_ficha(string enviado, string ruta, string ambito)
    {
        var ficha = FichaNueva();

        var (_, lineas) = await Pedir(Base + enviado + ficha);

        SinFicha(lineas, ficha);
        Registrado(lineas, Base + ruta, Base + ambito);
    }

    [Theory(Timeout = 60_000)]
    // El segmento de punto lo resuelve el servidor: «movil» desaparece.
    [InlineData("activacion/movil/../", "activacion/")]
    [InlineData("activacion/movill/", "activacion/movill/")]
    [InlineData("activaciones/movil/", "activaciones/movil/")]
    [InlineData("movil/", "movil/")]
    public async Task IT1293_AC_1293_3_sin_el_prefijo_esperado_la_ficha_tampoco_queda(string enviado, string registrado)
    {
        var ficha = FichaNueva();

        var (_, lineas) = await Pedir("/api/v1/syn/" + enviado + ficha);

        SinFicha(lineas, ficha);
        var esperada = "/api/v1/syn/" + registrado + Marcador;
        Registrado(lineas, esperada, esperada);
    }

    [Theory(Timeout = 60_000)]
    [InlineData("/syn/activacion/movil%5C", "/syn/activacion/movil%{ficha}")]
    [InlineData("/api%5Cv1%5Csyn%5Cactivacion%5Cmovil%5C", "/api%5Cv1%5Csyn%5Cactivacion%5Cmovil%{ficha}")]
    public async Task IT1293_AC_1293_4_con_la_aplicacion_web_la_ficha_no_queda_en_ningun_registro(string enviado, string ambito)
    {
        var carpeta = Directory.CreateTempSubdirectory("plataforma-web-");
        try
        {
            File.WriteAllText(Path.Combine(carpeta.FullName, "index.html"), "<html>INDICE</html>");
            using var fabrica = new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
            {
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
                ["Plataforma:Web:Ruta"] = carpeta.FullName,
            });
            fabrica.UseKestrel(0);
            fabrica.StartServer();
            var ficha = FichaNueva();

            var (estado, lineas) = await Pedir(fabrica, enviado + ficha);

            Assert.Equal(HttpStatusCode.OK, estado);
            Assert.Contains(lineas, l => l.Categoria == CategoriaEstaticos);
            SinFicha(lineas, ficha);
            Registrado(lineas, "/index.html", ambito);
        }
        finally
        {
            carpeta.Delete(recursive: true);
        }
    }

    [Theory(Timeout = 60_000)]
    [InlineData(64, true)]
    [InlineData(63, false)]
    [InlineData(63, true)]
    // El umbral: desde 48 se oculta.
    [InlineData(48, false)]
    public async Task IT1293_AC_1293_5_en_minusculas_o_recortada_la_ficha_tampoco_queda(int largo, bool minusculas)
    {
        var ficha = FichaNueva()[..largo];
        if (minusculas)
        {
            ficha = ficha.ToLowerInvariant();
        }

        var (_, lineas) = await Pedir(Base + "movil%5C" + ficha);

        SinFicha(lineas, ficha);
        Registrado(lineas, Base + "movil\\{ficha}", Base + "movil%{ficha}");
    }

    // inicio: posición en Ruta donde empieza la ficha. Entre 153 y 192 el recorte a 200 la parte; después de 200 queda fuera.
    [Theory(Timeout = 60_000)]
    [InlineData("movil/", "movil/", "movil/", 153)]
    [InlineData("movil/", "movil/", "movil/", 192)]
    [InlineData("movil/", "movil/", "movil/", 260)]
    [InlineData("movil%5C", "movil\\", "movil%", 153)]
    [InlineData("movil%5C", "movil\\", "movil%", 192)]
    [InlineData("movil%5C", "movil\\", "movil%", 260)]
    public async Task IT1293_AC_1293_6_una_ficha_mas_alla_del_recorte_no_deja_su_comienzo(string enviado, string ruta, string ambito, int inicio)
    {
        const string Antes = "/api/v1/";
        const string Tramo = "/syn/activacion/";
        // Relleno sin ningún hexadecimal: la ficha empieza justo en la posición pedida de la ruta.
        var relleno = new string('z', inicio - Antes.Length - Tramo.Length - ruta.Length);
        var ficha = FichaNueva();

        var (_, lineas) = await Pedir(Antes + relleno + Tramo + enviado + ficha);

        SinFicha(lineas, ficha);
        Assert.Equal(inicio, (Antes + relleno + Tramo + ruta).Length);
        Registrado(lineas, Antes + relleno + Tramo + ruta + Marcador, Antes + relleno + Tramo + ambito + Marcador);
    }

    [Theory(Timeout = 60_000)]
    [InlineData(32)]
    [InlineData(40)]
    [InlineData(47)]
    public async Task IT1293_AC_1293_7_un_tramo_hexadecimal_mas_corto_se_registra_tal_cual(int largo)
    {
        var ruta = "/api/v1/syn/equipo/" + FichaNueva()[..largo];

        var (_, lineas) = await Pedir(ruta);

        Registrado(lineas, ruta, ruta);
    }

    [Theory(Timeout = 60_000)]
    [InlineData("movilidad")]
    [InlineData("movil-x/abc")]
    [InlineData("movil")]
    public async Task IT1293_AC_1293_7_lo_que_no_lleva_ficha_se_registra_igual_que_antes(string tramo)
    {
        var (_, lineas) = await Pedir(Base + tramo);

        Registrado(lineas, Base + tramo, Base + tramo);
    }

    [Fact(Timeout = 60_000)]
    public async Task IT1293_AC_1293_8_la_ficha_que_no_quedo_en_el_registro_sigue_descargando()
    {
        // Ficha de un archivo de prueba, generada al correr por la entrega real.
        var viva = _fabrica.Services.GetRequiredService<IEntregaUnica>().Depositar(new ArchivoDeEntrega([1, 2, 3], "application/octet-stream", "prueba.bin"));

        var (invertida, antes) = await Pedir(Base + "movil%5C" + viva);
        var (valida, despues) = await Pedir(Base + "movil/" + viva);

        Assert.Equal(HttpStatusCode.NotFound, invertida);
        SinFicha(antes, viva);
        Assert.Equal(HttpStatusCode.OK, valida);
        SinFicha(despues, viva);
    }

    // Sin cronómetro: si el patrón vuelve a ser cuadrático salta su tope y la ruta entera se sustituye por el marcador.
    [Fact(Timeout = 60_000)]
    public async Task IT1293_AC_1293_9_una_ruta_con_miles_de_barras_se_registra_como_llego()
    {
        const string Antes = "/api/v1/";
        var ruta = Antes + new string('/', 8000 - Antes.Length);

        var (_, lineas) = await Pedir(ruta);

        Registrado(lineas, ruta, ruta);
    }

    [Fact(Timeout = 60_000)]
    public async Task IT1293_AC_1293_9_con_miles_de_barras_antes_de_la_ficha_solo_se_oculta_la_ficha()
    {
        var antes = Base + "movil" + new string('/', 7000);
        var ficha = FichaNueva();

        var (_, lineas) = await Pedir(antes + ficha);

        SinFicha(lineas, ficha);
        Registrado(lineas, antes + Marcador, antes + Marcador);
    }
}
