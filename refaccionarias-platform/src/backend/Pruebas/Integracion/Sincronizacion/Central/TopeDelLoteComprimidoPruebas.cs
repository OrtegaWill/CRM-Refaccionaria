using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using static Plataforma.Pruebas.Integracion.Sincronizacion.Central.ArnesDeAplicacion;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-1251, parte A (SPEC-SYN-002 §7.1, §10 y §12): el tope de <c>POST /eventos</c> contra Kestrel real. Un cuerpo que pasa de 1 MiB (comprimido o no)
/// responde 413, un gzip dañado responde 400, nada se escribe en los rechazos y el central sigue atendiendo. <c>BytesPorLote</c> por encima del tope de
/// la ruta impide arrancar. Tamaños y textos con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class TopeDelLoteComprimidoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const int Tope = 1_048_576;
    private const string ClaveDelLote = "Plataforma:Sincronizacion:Enlace:BytesPorLote";

    /// <summary>Un central con Kestrel, un enlace con token y un cliente propio: el del arnés no comprime.</summary>
    private sealed class Montaje(EscenarioCentral central, string token, ServidorDePrueba servidor) : IAsyncDisposable
    {
        private readonly HttpClient _http = new(new SocketsHttpHandler { Expect100ContinueTimeout = TimeSpan.FromSeconds(60) }) { BaseAddress = central.DireccionKestrel };

        public async Task<(HttpStatusCode Estado, string Texto)> EnviarAsync(byte[] cuerpo, bool gzip)
        {
            using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/syn/enlace/eventos") { Content = new ByteArrayContent(cuerpo) };
            peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            peticion.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            if (gzip)
            {
                peticion.Content.Headers.ContentEncoding.Add("gzip");
            }
            else
            {
                // El servidor rechaza por Content-Length antes de pedir el cuerpo: sin esto podría cerrar la conexión a media subida.
                peticion.Headers.ExpectContinue = true;
            }

            using var respuesta = await _http.SendAsync(peticion);
            return (respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync());
        }

        public Task<long> FilasAsync() => NumeroAsync(central, "SELECT COUNT(*) FROM syn_bandeja_entrada");

        public async ValueTask DisposeAsync()
        {
            _http.Dispose();
            servidor.Dispose();
            await central.DisposeAsync();
        }
    }

    private async Task<Montaje> MontarAsync()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, conKestrel: true);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(S1);
        return new Montaje(c, token, servidor);
    }

    /// <summary>Lote válido de dos eventos desde la secuencia dada, con espacios al final hasta medir <paramref name="total"/> bytes (0: sin relleno).</summary>
    private static byte[] LoteDe(long desde, int total = 0)
    {
        var json = Lote(S1, desde, [Linea(desde, G(desde)), Linea(desde + 1, G(desde + 1))]);
        var bytes = Encoding.UTF8.GetBytes(total == 0 ? json : json.PadRight(total));
        Assert.True(total == 0 || bytes.Length == total, $"El cuerpo mide {bytes.Length} bytes.");
        return bytes;
    }

    private static byte[] Gzip(byte[] datos)
    {
        using var salida = new MemoryStream();
        using (var compresor = new GZipStream(salida, CompressionLevel.Optimal, leaveOpen: true))
        {
            compresor.Write(datos);
        }

        return salida.ToArray();
    }

    private static void EsDelContrato((HttpStatusCode Estado, string Texto) r, int estado, string? motivo)
    {
        Assert.True((int)r.Estado == estado, $"Se esperaba {estado} y llegó {(int)r.Estado}: {r.Texto}");
        var cuerpo = JsonElement.Parse(r.Texto);
        Assert.Equal("syn.peticion_mal_formada", cuerpo.GetProperty("codigo").GetString());
        Assert.False(string.IsNullOrWhiteSpace(cuerpo.GetProperty("correlacion").GetString()));
        Assert.Equal(motivo, cuerpo.TryGetProperty("motivo", out var m) ? m.GetString() : null);
    }

    private static async Task AceptaAsync(Montaje m, byte[] cuerpo, long filas)
    {
        var r = await m.EnviarAsync(cuerpo, gzip: true);
        Assert.True(r.Estado == HttpStatusCode.OK, $"{(int)r.Estado}: {r.Texto}");
        Assert.Equal(filas, await m.FilasAsync());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1251_1_gzip_justo_en_el_tope_se_guarda_y_con_un_byte_mas_responde_413_sin_escribir()
    {
        await using var m = await MontarAsync();
        await AceptaAsync(m, Gzip(LoteDe(1, Tope)), 2);

        var r = await m.EnviarAsync(Gzip(LoteDe(3, Tope + 1)), gzip: true);

        EsDelContrato(r, 413, "lote_excede_el_tope");
        Assert.Equal(2, await m.FilasAsync());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1251_2_sin_comprimir_con_un_byte_mas_que_el_tope_responde_413_sin_escribir()
    {
        await using var m = await MontarAsync();

        var r = await m.EnviarAsync(LoteDe(1, Tope + 1), gzip: false);

        EsDelContrato(r, 413, "lote_excede_el_tope");
        Assert.Equal(0, await m.FilasAsync());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1251_3_una_bomba_gzip_de_50_MiB_responde_413_y_el_central_sigue_atendiendo()
    {
        await using var m = await MontarAsync();
        var bomba = Gzip(LoteDe(1, 52_428_800));
        Assert.True(bomba.Length < Tope, $"La bomba comprimida mide {bomba.Length} bytes.");

        var r = await m.EnviarAsync(bomba, gzip: true);

        EsDelContrato(r, 413, "lote_excede_el_tope");
        Assert.Equal(0, await m.FilasAsync());
        await AceptaAsync(m, Gzip(LoteDe(1)), 2);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1251_4_un_gzip_danado_responde_400_y_el_central_sigue_atendiendo()
    {
        await using var m = await MontarAsync();

        var r = await m.EnviarAsync("no es gzip"u8.ToArray(), gzip: true);

        EsDelContrato(r, 400, null);
        Assert.Equal(0, await m.FilasAsync());
        await AceptaAsync(m, Gzip(LoteDe(1)), 2);
    }

    private static Dictionary<string, string?> ConLoteDe(string bytes) => new() { [ClaveDelLote] = bytes };

    private static void NombraLaClaveYElMaximo(OptionsValidationException error)
    {
        Assert.Contains("Plataforma:Sincronizacion:Enlace:BytesPorLote", error.Message, StringComparison.Ordinal);
        Assert.Contains("1048576", error.Message, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1251_5_el_central_no_arranca_con_BytesPorLote_mayor_que_el_tope_y_si_con_el_tope()
    {
        NombraLaClaveYElMaximo(await Assert.ThrowsAsync<OptionsValidationException>(
            async () => await (await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: ConLoteDe("1048577"))).DisposeAsync()));

        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: ConLoteDe("1048576"));
        Assert.NotNull(c.Servicios);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1251_5_la_sucursal_no_arranca_con_BytesPorLote_mayor_que_el_tope_y_si_con_el_tope()
    {
        NombraLaClaveYElMaximo(await Assert.ThrowsAsync<OptionsValidationException>(
            async () => (await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, ConLoteDe("1048577"))).Dispose()));

        using var s = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, ConLoteDe("1048576"));
        Assert.NotNull(s.Servicios);
    }
}
