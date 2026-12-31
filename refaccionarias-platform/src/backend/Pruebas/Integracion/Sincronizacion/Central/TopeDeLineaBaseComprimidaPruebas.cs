using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-1251, parte B (SPEC-SYN-002 §7.1, §10 y §12): los topes de <c>/linea-base</c>, sus partes y <c>/conciliaciones</c> contra Kestrel real. Un cuerpo gzip
/// que infla a más del tope de la ruta responde 413, un gzip dañado responde 400, nada se escribe en los rechazos y el central sigue atendiendo.
/// Tamaños y textos con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class TopeDeLineaBaseComprimidaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const int Tope = 1_048_576;
    private const int TopeDeParte = 67_108_864;
    private const string Partes = "/linea-base/00000000-0000-7000-8000-0000000c1251/partes/1";
    private const string Apertura =
        "{\"id\":\"00000000-0000-7000-8000-0000000c1251\",\"epoca\":1,\"corte\":0,\"partes\":1,\"totales\":[{\"modulo\":\"pruebad\",\"totales\":{\"ventas\":0,\"importe\":0}}]}";

    private const string Conciliacion = "{\"dia\":\"2026-11-29\",\"modulos\":[{\"modulo\":\"pruebad\",\"totales\":{\"ventas\":0,\"importe\":0}}]}";

    private static readonly string Parte =
        "{\"modulo\":\"pruebad\",\"numero\":1,\"resumen\":\"" + Convert.ToHexStringLower(SHA256.HashData("[]"u8)) + "\",\"contenido\":\"[]\"}";

    /// <summary>Un central con Kestrel, un enlace con token y un cliente propio: el del arnés no comprime.</summary>
    private sealed class Montaje(EscenarioCentral central, string token, ServidorDePrueba servidor) : IAsyncDisposable
    {
        private readonly HttpClient _http = new() { BaseAddress = central.DireccionKestrel };

        public async Task<(HttpStatusCode Estado, string Texto)> EnviarAsync(HttpMethod metodo, string ruta, byte[] gzip)
        {
            using var peticion = new HttpRequestMessage(metodo, "/api/v1/syn/enlace" + ruta) { Content = new ByteArrayContent(gzip) };
            peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            peticion.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            peticion.Content.Headers.ContentEncoding.Add("gzip");
            using var respuesta = await _http.SendAsync(peticion);
            return (respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync());
        }

        public async Task<long> FilasAsync() => Convert.ToInt64(
            await central.EscalarAsync("SELECT (SELECT COUNT(*) FROM syn_linea_base) + (SELECT COUNT(*) FROM syn_linea_base_parte) + (SELECT COUNT(*) FROM syn_conciliacion)"),
            CultureInfo.InvariantCulture);

        public async ValueTask DisposeAsync()
        {
            _http.Dispose();
            servidor.Dispose();
            await central.DisposeAsync();
        }
    }

    private async Task<Montaje> MontarAsync()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, servicios: ModuloDeVentasDePrueba.Servicios(new()), conKestrel: true);
        _ = await c.EjecutarSqlAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(EscenarioDeSesion.SucursalId);
        return new Montaje(c, token, servidor);
    }

    /// <summary>El JSON válido comprimido, con espacios al final hasta medir <paramref name="total"/> bytes descomprimido (0: sin relleno).</summary>
    private static byte[] Gzip(string json, int total = 0)
    {
        var datos = Encoding.UTF8.GetBytes(json.PadRight(total));
        Assert.True(total == 0 || datos.Length == total, $"El cuerpo mide {datos.Length} bytes.");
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

    /// <summary>La petición válida se acepta y deja exactamente una fila más: así los rechazos de la prueba no se deben a otra causa.</summary>
    private static async Task AceptaAsync(Montaje m, HttpMethod metodo, string ruta, byte[] gzip)
    {
        var antes = await m.FilasAsync();
        var r = await m.EnviarAsync(metodo, ruta, gzip);
        Assert.True(r.Estado == HttpStatusCode.OK, $"{(int)r.Estado}: {r.Texto}");
        Assert.Equal(antes + 1, await m.FilasAsync());
    }

    [Theory(Timeout = 300_000)]
    [InlineData("/linea-base", Apertura)]
    [InlineData("/conciliaciones", Conciliacion)]
    public async Task AC_1251_7_gzip_con_un_byte_mas_que_1_MiB_responde_413_sin_escribir_y_justo_en_el_tope_se_guarda(string ruta, string json)
    {
        await using var m = await MontarAsync();

        var r = await m.EnviarAsync(HttpMethod.Post, ruta, Gzip(json, Tope + 1));

        EsDelContrato(r, 413, "lote_excede_el_tope");
        Assert.Equal(0, await m.FilasAsync());
        await AceptaAsync(m, HttpMethod.Post, ruta, Gzip(json, Tope));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1251_8_una_parte_gzip_con_un_byte_mas_que_64_MiB_responde_413_sin_escribir_y_justo_en_el_tope_se_guarda()
    {
        await using var m = await MontarAsync();
        await AceptaAsync(m, HttpMethod.Post, "/linea-base", Gzip(Apertura));

        var r = await m.EnviarAsync(HttpMethod.Put, Partes, Gzip(Parte, TopeDeParte + 1));

        EsDelContrato(r, 413, "lote_excede_el_tope");
        Assert.Equal(1, await m.FilasAsync());
        await AceptaAsync(m, HttpMethod.Put, Partes, Gzip(Parte, TopeDeParte));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_1251_9_un_gzip_danado_responde_400_en_las_tres_rutas_sin_escribir_y_el_central_sigue_atendiendo()
    {
        await using var m = await MontarAsync();
        (HttpMethod Metodo, string Ruta, string Json)[] rutas =
            [(HttpMethod.Post, "/linea-base", Apertura), (HttpMethod.Put, Partes, Parte), (HttpMethod.Post, "/conciliaciones", Conciliacion)];
        var danados = new List<(HttpStatusCode Estado, string Texto)>();
        foreach (var (metodo, ruta, _) in rutas)
        {
            danados.Add(await m.EnviarAsync(metodo, ruta, "no es gzip"u8.ToArray()));
        }

        Assert.Equal([400, 400, 400], danados.Select(r => (int)r.Estado));
        Assert.All(danados, r => EsDelContrato(r, 400, null));
        Assert.Equal(0, await m.FilasAsync());
        foreach (var (metodo, ruta, json) in rutas)
        {
            await AceptaAsync(m, metodo, ruta, Gzip(json));
        }
    }
}
