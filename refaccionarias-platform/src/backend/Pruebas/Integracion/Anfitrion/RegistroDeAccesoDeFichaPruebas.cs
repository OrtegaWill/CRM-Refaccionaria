using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Sincronizacion.Aplicacion;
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

    private Task<IReadOnlyList<LineaRegistro>> Pedir(HttpMethod metodo, string ruta) => Pedir(_fabrica, metodo, ruta, null);

    private static async Task<IReadOnlyList<LineaRegistro>> Pedir(FabricaAnfitrion _fabrica, HttpMethod metodo, string ruta, HttpStatusCode? esperado)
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
        if (esperado is { } codigo)
        {
            Assert.Equal(codigo, respuesta.StatusCode);
        }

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

    [Fact(Timeout = 60_000)]
    public async Task AC_IT1173_6_con_barras_repetidas_la_ficha_tampoco_aparece()
    {
        var lineas = await Pedir(HttpMethod.Get, "/api/v1/syn/activacion/movil//" + FichaA);

        Assert.Equal("/api/v1/syn/activacion/movil//{ficha}", Ruta(lineas));
        SinFragmento(lineas, FichaA[..8]);
    }

    [Theory(Timeout = 60_000)]
    [InlineData("dominio", HttpStatusCode.UnprocessableEntity, "Regla de dominio")]
    [InlineData("bloqueo", HttpStatusCode.Conflict, "La base revirtió por un bloqueo")]
    [InlineData("no-controlada", HttpStatusCode.InternalServerError, "Error no controlado")]
    public async Task AC_IT1173_7_una_excepcion_en_la_descarga_no_deja_la_ficha_en_ningun_registro(string tipo, HttpStatusCode estado, string inicio)
    {
        // La ruta real de la descarga, con una entrega que falla: así pasa por el manejo de errores.
        using var fabrica = new FabricaAnfitrion().ConServicios(s => s.AddSingleton<IEntregaUnica>(new EntregaQueFalla(tipo)));

        var lineas = await Pedir(fabrica, HttpMethod.Get, "/api/v1/syn/activacion/movil/" + FichaA, estado);

        var error = Assert.Single(lineas, l => l.Mensaje.StartsWith(inicio, StringComparison.Ordinal));
        Assert.NotNull(error.Excepcion);
        Assert.Equal(Marcado, Assert.IsType<string>(error.Propiedades["Ruta"]));
        Assert.EndsWith(Marcado, error.Mensaje, StringComparison.Ordinal);
        SinFragmento(lineas, FichaA[..8]);
    }

    [Fact(Timeout = 60_000)]
    public async Task AC_IT1173_8_el_texto_del_ambito_se_conserva_y_va_sin_ficha()
    {
        var textos = new TextosDeAmbito();
        using var fabrica = new FabricaAnfitrion(new ModuloPrueba()).ConServicios(s => s.AddSingleton<ILoggerProvider>(textos));

        await Pedir(fabrica, HttpMethod.Get, "/api/v1/syn/activacion/movil/" + FichaA, null);

        var vistos = textos.Vistos;
        Assert.Contains(vistos, t => t.StartsWith("RequestPath:" + Marcado + " RequestId:", StringComparison.Ordinal));
        Assert.DoesNotContain(vistos, t => t.Contains(FichaA[..8], StringComparison.Ordinal));
    }

    private sealed class EntregaQueFalla(string tipo) : IEntregaUnica
    {
        public string Depositar(ArchivoDeEntrega archivo) => throw new NotSupportedException();

        public ArchivoDeEntrega? Retirar(string ficha) => throw (tipo switch
        {
            "dominio" => new ReglaDeDominioException(new ErrorRegla("prueba.regla", "Regla de prueba")),
            "bloqueo" => (Exception)Activator.CreateInstance(
                typeof(MySqlException), BindingFlags.Instance | BindingFlags.NonPublic, null, [MySqlErrorCode.LockDeadlock, "Bloqueo de prueba"], null)!,
            _ => new InvalidOperationException("Fallo de prueba"),
        });
    }

    /// <summary>Guarda el texto de cada ámbito vigente, como lo escribe una consola con <c>IncludeScopes</c>.</summary>
    private sealed class TextosDeAmbito : ILoggerProvider, ISupportExternalScope, ILogger
    {
        private readonly ConcurrentQueue<string> _vistos = new();
        private IExternalScopeProvider _ambitos = new LoggerExternalScopeProvider();

        public IReadOnlyCollection<string> Vistos => [.. _vistos];

        public ILogger CreateLogger(string categoryName) => this;

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _ambitos = scopeProvider;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => _ambitos.Push(state);

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _ambitos.ForEachScope((ambito, cola) => cola.Enqueue(ambito?.ToString() ?? string.Empty), _vistos);

        public void Dispose()
        {
        }
    }
}
