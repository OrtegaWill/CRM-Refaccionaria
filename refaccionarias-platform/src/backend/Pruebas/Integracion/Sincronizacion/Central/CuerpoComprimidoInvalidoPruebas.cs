using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Plataforma.Anfitrion.Central;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;
using static Plataforma.Pruebas.Integracion.Sincronizacion.Central.ArnesDeAplicacion;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-1259 (SPEC-SYN-002 §14; catalogo-api §1): contra Kestrel real, un cuerpo comprimido que no se puede leer responde el 400 del contrato de la ruta,
/// sin error en el registro del central, y el central solo descomprime gzip. Rutas, códigos y estados con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class CuerpoComprimidoInvalidoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Syn = "syn.peticion_mal_formada";
    private const string Core = "core.peticion_mal_formada";

    private static readonly (string Ruta, string Codigo, int Estado)[] SinToken =
    [
        ("/api/v1/syn/enlace/alta", Syn, 422),
        ("/api/v1/syn/enlace/desafios", Syn, 403),
        ("/api/v1/syn/enlace/accesos", Syn, 403),
        ("/api/v1/syn/emergencia/sesion/desafio", Syn, 403),
        ("/api/v1/syn/emergencia/sesion", Core, 401),
        ("/api/v1/portal/sesiones", Core, 401),
        ("/api/v1/portal/invitaciones/aceptar", Core, 404),
    ];

    public static TheoryData<string, string> RutasConCodigo
    {
        get
        {
            var datos = new TheoryData<string, string>();
            foreach (var r in SinToken)
            {
                datos.Add(r.Ruta, r.Codigo);
            }

            return datos;
        }
    }

    public static TheoryData<string, int> RutasConEstado
    {
        get
        {
            var datos = new TheoryData<string, int>();
            foreach (var r in SinToken)
            {
                datos.Add(r.Ruta, r.Estado);
            }

            return datos;
        }
    }

    /// <summary>Los errores que registra el canal del central, que es quien convierte una excepción sin capturar en 500.</summary>
    private sealed class RegistroDelCanal : ILogger<CanalDelCentral>
    {
        public ConcurrentQueue<string> Errores { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error)
            {
                Errores.Enqueue(formatter(state, exception) + " " + exception?.GetType().Name);
            }
        }
    }

    private sealed class Montaje(EscenarioCentral central, RegistroDelCanal registro) : IAsyncDisposable
    {
        private readonly HttpClient _http = new() { BaseAddress = central.DireccionKestrel };

        public EscenarioCentral C { get; } = central;

        public RegistroDelCanal Registro { get; } = registro;

        public async Task<(int Estado, string Texto)> EnviarAsync(string ruta, byte[] cuerpo, string codificacion, string? token = null, HttpMethod? metodo = null)
        {
            using var peticion = new HttpRequestMessage(metodo ?? HttpMethod.Post, ruta) { Content = new ByteArrayContent(cuerpo) };
            peticion.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            peticion.Content.Headers.ContentEncoding.Add(codificacion);
            if (token is not null)
            {
                peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            using var respuesta = await _http.SendAsync(peticion);
            return ((int)respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync());
        }

        public async ValueTask DisposeAsync()
        {
            _http.Dispose();
            await C.DisposeAsync();
        }
    }

    private async Task<Montaje> MontarAsync()
    {
        var registro = new RegistroDelCanal();
        var c = await EscenarioCentral.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, servicios: s => s.AddSingleton<ILogger<CanalDelCentral>>(registro), conKestrel: true);
        Assert.Same(registro, c.Servicios.GetRequiredService<ILogger<CanalDelCentral>>());
        return new Montaje(c, registro);
    }

    private static byte[] Invalido() => [.. Enumerable.Repeat((byte)0xFF, 16)];

    private static byte[] Comprimido(string codificacion)
    {
        using var salida = new MemoryStream();
        using (Stream compresor = codificacion switch
        {
            "br" => new BrotliStream(salida, CompressionLevel.Optimal, leaveOpen: true),
            "deflate" => new ZLibStream(salida, CompressionLevel.Optimal, leaveOpen: true),
            _ => new GZipStream(salida, CompressionLevel.Optimal, leaveOpen: true),
        })
        {
            compresor.Write("{}"u8);
        }

        return salida.ToArray();
    }

    private static void EsDelContrato(Montaje m, (int Estado, string Texto) r, string codigo)
    {
        Assert.True(r.Estado == 400, $"Se esperaba 400 y llegó {r.Estado}: {r.Texto}");
        var cuerpo = JsonElement.Parse(r.Texto);
        Assert.Equal(codigo, cuerpo.GetProperty("codigo").GetString());
        Assert.False(string.IsNullOrWhiteSpace(cuerpo.GetProperty("correlacion").GetString()));
        Assert.Empty(m.Registro.Errores);
    }

    private async Task InvalidoRespondeElContratoAsync(string codificacion, string ruta, string codigo)
    {
        await using var m = await MontarAsync();

        var r = await m.EnviarAsync(ruta, Invalido(), codificacion);

        EsDelContrato(m, r, codigo);
    }

    [Theory(Timeout = 300_000)]
    [MemberData(nameof(RutasConCodigo))]
    public Task AC_1259_1_br_invalido_responde_400_del_contrato(string ruta, string codigo) => InvalidoRespondeElContratoAsync("br", ruta, codigo);

    [Theory(Timeout = 300_000)]
    [MemberData(nameof(RutasConCodigo))]
    public Task AC_1259_2_deflate_invalido_responde_400_del_contrato(string ruta, string codigo) => InvalidoRespondeElContratoAsync("deflate", ruta, codigo);

    [Theory(Timeout = 300_000)]
    [MemberData(nameof(RutasConCodigo))]
    public Task AC_1259_3_gzip_invalido_responde_400_del_contrato(string ruta, string codigo) => InvalidoRespondeElContratoAsync("gzip", ruta, codigo);

    [Theory(Timeout = 300_000)]
    [MemberData(nameof(RutasConCodigo))]
    public async Task AC_1259_4_br_y_deflate_validos_no_se_descomprimen_y_responden_400_del_contrato(string ruta, string codigo)
    {
        await using var m = await MontarAsync();

        var br = await m.EnviarAsync(ruta, Comprimido("br"), "br");
        var deflate = await m.EnviarAsync(ruta, Comprimido("deflate"), "deflate");

        EsDelContrato(m, br, codigo);
        EsDelContrato(m, deflate, codigo);
    }

    [Theory(Timeout = 300_000)]
    [MemberData(nameof(RutasConEstado))]
    public async Task AC_1259_5_gzip_valido_se_atiende(string ruta, int estado)
    {
        await using var m = await MontarAsync();

        var r = await m.EnviarAsync(ruta, Comprimido("gzip"), "gzip");

        Assert.True(r.Estado == estado, $"Se esperaba {estado} y llegó {r.Estado}: {r.Texto}");
    }

    [Theory(Timeout = 300_000)]
    [InlineData("gzip")]
    [InlineData("br")]
    public async Task AC_1259_6_latido_con_token_y_cuerpo_invalido_responde_400_del_contrato(string codificacion)
    {
        await using var m = await MontarAsync();
        var (_, token, servidor) = await m.C.EnlaceConTokenAsync(S1);
        using var _ = servidor;

        var r = await m.EnviarAsync("/api/v1/syn/enlace/latido", Invalido(), codificacion, token);

        EsDelContrato(m, r, Syn);
    }

    [Theory(Timeout = 300_000)]
    [InlineData("/api/v1/syn/enlace/eventos")]
    [InlineData("/api/v1/syn/enlace/linea-base")]
    [InlineData("/api/v1/syn/enlace/conciliaciones")]
    public async Task AC_1259_7_br_invalido_con_token_responde_400_del_contrato_sin_escribir(string ruta)
    {
        const string Filas = "SELECT (SELECT COUNT(*) FROM syn_bandeja_entrada) + (SELECT COUNT(*) FROM syn_linea_base) "
            + "+ (SELECT COUNT(*) FROM syn_linea_base_parte) + (SELECT COUNT(*) FROM syn_conciliacion)";
        await using var m = await MontarAsync();
        var (_, token, servidor) = await m.C.EnlaceConTokenAsync(S1);
        using var _ = servidor;
        var antes = await NumeroAsync(m.C, Filas);

        var r = await m.EnviarAsync(ruta, Invalido(), "br", token);

        EsDelContrato(m, r, Syn);
        Assert.Equal(antes, await NumeroAsync(m.C, Filas));
    }
}
