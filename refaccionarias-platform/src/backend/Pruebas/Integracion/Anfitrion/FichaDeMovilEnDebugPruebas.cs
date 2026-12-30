using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>
/// IT-1295 / NFR-OBS-04 (SPEC-SYN-001 §5): con el registro en Debug o Trace, ninguna categoría de <c>Microsoft.*</c> escribe la ficha de descarga
/// del móvil (enrutado, Kestrel, archivos estáticos). Corre sobre Kestrel real y la petición viaja tal cual se escribe. Fichas falsas generadas aquí.
/// </summary>
public sealed class FichaDeMovilEnDebugPruebas : IDisposable
{
    private const string Base = "/api/v1/syn/activacion/";
    private const string Enrutado = "Microsoft.AspNetCore.Routing.Matching.DfaMatcher";
    private const string PeticionesMalas = "Microsoft.AspNetCore.Server.Kestrel.BadRequests";
    private const string Conexiones = "Microsoft.AspNetCore.Server.Kestrel.Connections";
    private const string Anfitrion = "Microsoft.AspNetCore.Hosting.Diagnostics";

    /// <summary>Con la máquina cargada un caso llega a 24 s; con 10 s fallaban por <see cref="TimeoutException"/>.</summary>
    private static readonly TimeSpan Tope = TimeSpan.FromSeconds(30);

    private static readonly IReadOnlyDictionary<string, string?> EnTrace = new Dictionary<string, string?>
    {
        ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
        ["Logging:LogLevel:Default"] = "Trace",
        ["Logging:LogLevel:Microsoft"] = "Trace",
        ["Logging:LogLevel:Microsoft.AspNetCore"] = "Trace",
    };

    private readonly string _web = Directory.CreateTempSubdirectory("it1295-").FullName;
    private FabricaAnfitrion? _fabrica;

    public void Dispose()
    {
        _fabrica?.Dispose();
        Directory.Delete(_web, recursive: true);
    }

    private static string FichaFalsa() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private FabricaAnfitrion Arrancar(params (string Clave, string Valor)[] extra) => Arrancar(null, extra);

    private FabricaAnfitrion Arrancar(Action<KestrelServerOptions>? escuchar, params (string Clave, string Valor)[] extra)
    {
        var configuracion = new Dictionary<string, string?>(EnTrace);
        foreach (var (clave, valor) in extra)
        {
            configuracion[clave] = valor;
        }

        _fabrica = new FabricaAnfitrion().ConConfiguracion(configuracion);
        if (escuchar is null)
        {
            _fabrica.UseKestrel(0);
        }
        else
        {
            _fabrica.UseKestrel(escuchar);
        }

        _fabrica.StartServer();
        return _fabrica;
    }

    /// <summary>Escribe la petición en el conector tal cual y espera a que Kestrel cierre la conexión: ya no sale ninguna línea más de ella.</summary>
    private async Task<(int Estado, IReadOnlyList<LineaRegistro> Lineas)> Enviar(string lineaDePeticion)
    {
        using var cliente = _fabrica!.CreateClient();
        var destino = cliente.BaseAddress!;
        _fabrica.Registro.Limpiar();

        using var conector = new TcpClient();
        await conector.ConnectAsync(destino.Host, destino.Port);
        await using var flujo = conector.GetStream();
        await flujo.WriteAsync(Encoding.ASCII.GetBytes(lineaDePeticion + "\r\nHost: localhost\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
        using var respuesta = new MemoryStream();
        await flujo.CopyToAsync(respuesta).WaitAsync(Tope);
        var estado = int.Parse(Encoding.ASCII.GetString(respuesta.ToArray()).Split(' ')[1], CultureInfo.InvariantCulture);

        return (estado, await LineasAlCerrar());
    }

    private async Task<IReadOnlyList<LineaRegistro>> LineasAlCerrar()
    {
        var limite = DateTime.UtcNow + Tope;
        while (!_fabrica!.Registro.Lineas.Any(l => l.Categoria == Conexiones && l.Mensaje.EndsWith("stopped.", StringComparison.Ordinal)))
        {
            Assert.True(DateTime.UtcNow < limite, $"Kestrel no cerró la conexión en {Tope.TotalSeconds} s.");
            await Task.Delay(5);
        }

        return _fabrica.Registro.Lineas;
    }

    private static string Todo(LineaRegistro l) =>
        l.Mensaje + "|" + string.Join(",", l.Propiedades.Values) + "|" + string.Join(",", l.Ambitos.SelectMany(a => a.Values)) + "|" + l.Excepcion;

    /// <summary>Ni la ficha ni su comienzo en mensaje, propiedades, ámbitos ni excepción de ninguna línea de ninguna categoría y nivel.</summary>
    private static void SinFicha(IReadOnlyList<LineaRegistro> lineas, string ficha)
    {
        var con = lineas.Where(l => Todo(l).Contains(ficha[..8], StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.True(
            con.Count == 0,
            "Dejan la ficha:\n" + string.Join('\n', con.Select(l => $"[{l.Categoria}] {l.Nivel}: {Todo(l).Replace(ficha, "<FICHA>", StringComparison.OrdinalIgnoreCase)}")));
    }

    /// <summary>La categoría sigue escribiendo (no se calló): la línea está, con el marcador en lugar de la ficha.</summary>
    private static void ConMarcador(IReadOnlyList<LineaRegistro> lineas, string categoria) =>
        Assert.Contains(lineas, l => l.Categoria == categoria && l.Mensaje.Contains("movil/{ficha}", StringComparison.OrdinalIgnoreCase));

    [Fact(Timeout = 60_000)]
    public async Task IT1295_AC_1_la_descarga_valida_en_trace_no_deja_la_ficha_en_ninguna_categoria()
    {
        var fabrica = Arrancar();
        var viva = fabrica.Services.GetRequiredService<IEntregaUnica>().Depositar(new ArchivoDeEntrega([1, 2, 3], "application/octet-stream", "prueba.bin"));

        var (estado, lineas) = await Enviar($"GET {Base}movil/{viva} HTTP/1.1");

        Assert.Equal(200, estado);
        SinFicha(lineas, viva);
        ConMarcador(lineas, Enrutado);
        // La propiedad que escribe la consola JSON, no solo el texto.
        var conRuta = lineas.Where(l => l.Categoria == Enrutado && l.Propiedades.ContainsKey("Path")).ToList();
        Assert.NotEmpty(conRuta);
        Assert.All(conRuta, l => Assert.Equal(Base + "movil/{ficha}", l.Propiedades["Path"]!.ToString()));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("GET", "movil/{0}", 404)]
    [InlineData("HEAD", "movil/{0}", 405)]
    [InlineData("POST", "movil/{0}", 405)]
    [InlineData("OPTIONS", "movil/{0}", 405)]
    [InlineData("GET", "Movil/{0}/", 404)]
    [InlineData("GET", "movil%2F{0}", 404)]
    [InlineData("GET", "movil//{0}", 404)]
    // La ficha cae en otro renglón del texto: se limpia entero.
    [InlineData("GET", "movil/%0A{0}", 404)]
    public async Task IT1295_AC_2_las_demas_peticiones_con_ficha_tampoco(string metodo, string tramo, int esperado)
    {
        Arrancar();
        var ficha = FichaFalsa();

        var (estado, lineas) = await Enviar($"{metodo} {Base}{string.Format(CultureInfo.InvariantCulture, tramo, ficha)} HTTP/1.1");

        Assert.Equal(esperado, estado);
        SinFicha(lineas, ficha);
        Assert.Contains(lineas, l => l.Categoria == Enrutado);
    }

    /// <summary>Fuera del prefijo de la descarga: solo la forma de la ficha (IT-1293) la oculta en lo que escribe el enrutado.</summary>
    [Fact(Timeout = 60_000)]
    public async Task IT1295_AC_2_una_ficha_en_otra_ruta_de_sincronizacion_tampoco()
    {
        Arrancar();
        var ficha = FichaFalsa();

        var (estado, lineas) = await Enviar($"GET /api/v1/syn/dispositivos/{ficha} HTTP/1.1");

        Assert.Equal(404, estado);
        SinFicha(lineas, ficha);
        Assert.Contains(lineas, l => l.Categoria == Enrutado && l.Mensaje.Contains("syn/dispositivos/{ficha}", StringComparison.Ordinal));
    }

    /// <summary>
    /// Recortada a 40 y en otro renglón: la regla por forma (48 o más, IT-1293) ya no la reconoce; solo la oculta limpiar el texto entero.
    /// </summary>
    [Fact(Timeout = 60_000)]
    public async Task IT1295_AC_2_una_ficha_recortada_en_otro_renglon_tampoco()
    {
        Arrancar();
        var recortada = FichaFalsa()[..40];

        var (estado, lineas) = await Enviar($"GET {Base}movil/%0A{recortada} HTTP/1.1");

        Assert.Equal(404, estado);
        SinFicha(lineas, recortada);
        Assert.Contains(lineas, l => l.Categoria == Enrutado);
    }

    [Theory(Timeout = 60_000)]
    [InlineData("movil/")]
    // Con la m codificada la regla del prefijo no coincide: queda la de la forma (IT-1293).
    [InlineData("%6Dovil/")]
    public async Task IT1295_AC_3_una_linea_de_peticion_mal_formada_no_deja_la_ficha_ni_en_el_mensaje_ni_en_la_excepcion(string tramo)
    {
        Arrancar();
        var ficha = FichaFalsa();

        var (estado, lineas) = await Enviar($"GET {Base}{tramo}{ficha} HTTP/1.1 sobra");

        Assert.Equal(400, estado);
        SinFicha(lineas, ficha);
        var mala = Assert.Single(lineas, l => l.Categoria == PeticionesMalas);
        Assert.Contains(tramo + "{ficha}", mala.Mensaje, StringComparison.Ordinal);
        // La excepción se conserva como diagnóstico: su tipo y su motivo, sin la ficha.
        Assert.Contains("BadHttpRequestException", mala.Excepcion!.ToString(), StringComparison.Ordinal);
        Assert.Contains(tramo + "{ficha}", mala.Excepcion.Message, StringComparison.Ordinal);
    }

    /// <summary>Mensaje, propiedades y motivo limpios: la ruta va solo en la excepción interna y aun así la línea se reescribe.</summary>
    [Fact(Timeout = 60_000)]
    public async Task IT1295_AC_3_la_ruta_en_una_excepcion_interna_tampoco_queda()
    {
        await Task.Yield(); // xUnit solo acepta Timeout en pruebas async.
        var fabrica = Arrancar();
        var registro = fabrica.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Microsoft.Prueba");
        var ficha = FichaFalsa();
        var excepcion = new InvalidOperationException("motivo limpio", new InvalidOperationException($"{Base}movil/{ficha}"));

        fabrica.Registro.Limpiar();
        registro.LogDebug(excepcion, "Texto {Valor}", "limpio");

        var linea = Assert.Single(fabrica.Registro.Lineas, l => l.Categoria == "Microsoft.Prueba");
        SinFicha([linea], ficha);
        Assert.Equal("Texto limpio", linea.Mensaje);
        Assert.Contains("InvalidOperationException: motivo limpio", linea.Excepcion!.ToString(), StringComparison.Ordinal);
    }

    [Fact(Timeout = 60_000)]
    public async Task IT1295_AC_4_con_la_aplicacion_web_configurada_tampoco()
    {
        await File.WriteAllTextAsync(Path.Combine(_web, "index.html"), "<p>prueba</p>");
        Arrancar(("Plataforma:Web:Ruta", _web));
        var ficha = FichaFalsa();

        var (estado, lineas) = await Enviar($"GET {Base}movil/{ficha} HTTP/1.1");
        var (fuera, deNavegacion) = await Enviar($"GET /x{Base}movil/{ficha} HTTP/1.1");

        Assert.Equal(404, estado);
        SinFicha(lineas, ficha);
        Assert.Equal(200, fuera);
        SinFicha(deNavegacion, ficha);
        Assert.Contains(deNavegacion, l => l.Categoria.StartsWith("Microsoft.AspNetCore.StaticFiles", StringComparison.Ordinal));
    }

    [Fact(Timeout = 60_000)]
    public async Task IT1295_AC_5_si_la_configuracion_reactiva_el_registro_de_peticiones_de_ASPNET_tampoco()
    {
        // Una regla por proveedor gana sobre el filtro del anfitrión: el filtro por categoría no bastaría.
        var fabrica = Arrancar(($"Logging:{typeof(ProveedorRegistroCapturado).FullName}:LogLevel:{Anfitrion}", "Trace"));
        var viva = fabrica.Services.GetRequiredService<IEntregaUnica>().Depositar(new ArchivoDeEntrega([1, 2, 3], "application/octet-stream", "prueba.bin"));

        var (estado, lineas) = await Enviar($"GET {Base}movil/{viva} HTTP/1.1");

        Assert.Equal(200, estado);
        SinFicha(lineas, viva);
        Assert.Contains(lineas, l => l.Categoria == Anfitrion && l.Mensaje.StartsWith("Request starting", StringComparison.Ordinal));
    }

    /// <summary>HTTP/2 es lo que usa el navegador con HTTPS: Kestrel escribe además sus tramas en Trace.</summary>
    [Fact(Timeout = 60_000)]
    public async Task IT1295_AC_1_por_HTTP_2_la_descarga_valida_tampoco_la_deja()
    {
        var fabrica = Arrancar(o => o.Listen(IPAddress.Loopback, 0, l => l.Protocols = HttpProtocols.Http2));
        var viva = fabrica.Services.GetRequiredService<IEntregaUnica>().Depositar(new ArchivoDeEntrega([1, 2, 3], "application/octet-stream", "prueba.bin"));
        using (var cliente = fabrica.CreateClient())
        {
            var puerto = cliente.BaseAddress!.Port;
            fabrica.Registro.Limpiar();
            using var propio = new HttpClient();
            using var peticion = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{puerto}{Base}movil/{viva}")
            {
                Version = HttpVersion.Version20,
                VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            };
            using var respuesta = await propio.SendAsync(peticion);
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        }

        var lineas = await LineasAlCerrar();

        SinFicha(lineas, viva);
        ConMarcador(lineas, Enrutado);
        Assert.Contains(lineas, l => l.Categoria == "Microsoft.AspNetCore.Server.Kestrel.Http2");
    }

    [Fact(Timeout = 60_000)]
    public async Task IT1295_AC_6_lo_que_no_lleva_ficha_se_registra_igual_que_antes()
    {
        Arrancar();

        var (_, lineas) = await Enviar($"GET {Base}movilidad/x HTTP/1.1");

        var enrutado = Assert.Single(lineas, l => l.Categoria == Enrutado && l.Propiedades.ContainsKey("Path"));
        Assert.Equal(Base + "movilidad/x", enrutado.Propiedades["Path"]!.ToString());
        Assert.EndsWith($"'{Base}movilidad/x'", enrutado.Mensaje, StringComparison.Ordinal);
    }

    [Fact(Timeout = 60_000)]
    public async Task IT1295_AC_7_el_registro_de_la_plataforma_no_se_toca()
    {
        var fabrica = Arrancar();
        var registro = fabrica.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Plataforma.Prueba");
        var texto = Base + "movil/no-es-ficha";

        fabrica.Registro.Limpiar();
        registro.LogDebug("Texto {Valor}", texto);

        var linea = Assert.Single(fabrica.Registro.Lineas, l => l.Categoria == "Plataforma.Prueba");
        Assert.Equal(texto, linea.Propiedades["Valor"]);
    }
}
