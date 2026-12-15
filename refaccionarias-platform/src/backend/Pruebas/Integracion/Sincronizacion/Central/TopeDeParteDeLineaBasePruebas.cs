using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-684: tope de una parte de línea base en el central (5,000 filas y 8,388,608 bytes; literales propios, L4). Justo en el tope se guarda; con una fila o
/// un byte de más responde 422 sin guardar nada; y una parte ya guardada que lo pase rechaza el cierre sin cargar ninguna parte. Datos ficticios.
/// </summary>
public sealed class TopeDeParteDeLineaBasePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid Linea = Guid.Parse("00000000-0000-7000-8000-0000000c0684");

    private static string Hex(string t) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(t)));

    private static string Parte(int numero, string contenido) =>
        "{\"modulo\":\"pruebad\",\"numero\":" + numero + ",\"resumen\":\"" + Hex(contenido) + "\",\"contenido\":" + System.Text.Json.JsonSerializer.Serialize(contenido) + "}";

    private static string ConFilas(int cuantas) => "{\"filas\":[" + string.Join(",", Enumerable.Repeat("{}", cuantas)) + "]}";

    private static async Task<(EscenarioCentral Central, string Token, IDisposable Servidor)> AbrirAsync(MySqlDesechable mysql, string rutaMigraciones, int partes)
    {
        var central = await EscenarioCentral.CrearAsync(mysql, rutaMigraciones, servicios: ModuloDeVentasDePrueba.Servicios(new()));
        _ = await central.EjecutarSqlAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        var (_, token, servidor) = await central.EnlaceConTokenAsync(EscenarioDeSesion.SucursalId);
        var apertura = "{\"id\":\"" + Linea + "\",\"epoca\":1,\"corte\":0,\"partes\":" + partes + ",\"totales\":[{\"modulo\":\"pruebad\",\"totales\":{\"ventas\":0,\"importe\":0}}]}";
        Assert.Equal(HttpStatusCode.OK, (await central.ConTokenAsync("linea-base", token, apertura)).Estado);
        return (central, token, servidor);
    }

    private static async Task<long> PartesAsync(EscenarioCentral c) => Convert.ToInt64(await c.EscalarAsync("SELECT COUNT(*) FROM syn_linea_base_parte"), CultureInfo.InvariantCulture);

    [Fact(Timeout = 240_000)]
    public async Task IT684_1_con_5000_filas_se_guarda_y_con_5001_responde_422_sin_guardar()
    {
        var (c, token, servidor) = await AbrirAsync(MySql, RutaDeMigracionesDelProducto, 2);
        await using var _c = c;
        using var _s = servidor;

        var justo = await c.ConTokenAsync(HttpMethod.Put, $"linea-base/{Linea}/partes/1", token, Parte(1, ConFilas(5000)));
        var pasa = await c.ConTokenAsync(HttpMethod.Put, $"linea-base/{Linea}/partes/2", token, Parte(1, ConFilas(5001)));

        Assert.Equal(HttpStatusCode.OK, justo.Estado);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, pasa.Estado);
        Assert.Equal("syn.linea_base.parte_excede_el_tope", pasa.Cuerpo.GetProperty("codigo").GetString());
        Assert.Contains("5001 filas", pasa.Cuerpo.GetProperty("mensaje").GetString(), StringComparison.Ordinal);
        Assert.Equal(1, await PartesAsync(c));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT684_2_con_8388608_bytes_se_guarda_y_con_un_byte_mas_responde_422_aunque_no_traiga_filas()
    {
        var (c, token, servidor) = await AbrirAsync(MySql, RutaDeMigracionesDelProducto, 3);
        await using var _c = c;
        using var _s = servidor;

        // `{"t":"…"}` suma 8 bytes; la é pesa 2 en UTF-8 y 1 letra.
        var justo = await c.ConTokenAsync(HttpMethod.Put, $"linea-base/{Linea}/partes/1", token, Parte(1, "{\"t\":\"" + new string('x', 8_388_600) + "\"}"));
        var masUno = await c.ConTokenAsync(HttpMethod.Put, $"linea-base/{Linea}/partes/2", token, Parte(1, "{\"t\":\"" + new string('x', 8_388_601) + "\"}"));
        var acentos = await c.ConTokenAsync(HttpMethod.Put, $"linea-base/{Linea}/partes/3", token, Parte(1, "{\"t\":\"" + new string('é', 4_194_301) + "\"}"));

        Assert.Equal(HttpStatusCode.OK, justo.Estado);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, masUno.Estado);
        Assert.Equal("syn.linea_base.parte_excede_el_tope", masUno.Cuerpo.GetProperty("codigo").GetString());
        Assert.Contains("8388609 bytes", masUno.Cuerpo.GetProperty("mensaje").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, acentos.Estado);
        Assert.Equal(1, await PartesAsync(c));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT684_3_una_parte_ya_guardada_que_pasa_el_tope_rechaza_el_cierre_sin_cargar_ninguna_parte()
    {
        var (c, token, servidor) = await AbrirAsync(MySql, RutaDeMigracionesDelProducto, 2);
        await using var _c = c;
        using var _s = servidor;
        // La parte 1 no se puede cargar (no es JSON): si el cierre la cargara antes de ver el tope de la 2, fallaría con otro error.
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync(HttpMethod.Put, $"linea-base/{Linea}/partes/1", token, Parte(1, "sin json"))).Estado);
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync(HttpMethod.Put, $"linea-base/{Linea}/partes/2", token, Parte(2, ConFilas(1)))).Estado);
        // Subida anterior a esta ficha: la parte 2 ya estaba guardada con 5001 filas.
        _ = await c.EjecutarSqlAsync("UPDATE syn_linea_base_parte SET contenido = '" + ConFilas(5001) + "' WHERE numero = 2");

        var cierre = await c.ConTokenAsync($"linea-base/{Linea}/cerrar", token, "{}");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, cierre.Estado);
        Assert.Equal("syn.linea_base.no_cuadra", cierre.Cuerpo.GetProperty("codigo").GetString());
        Assert.Contains("parte_excede_el_tope", cierre.Cuerpo.ToString(), StringComparison.Ordinal);
        Assert.Equal("rechazada", Convert.ToString(await c.EscalarAsync("SELECT estado FROM syn_linea_base"), CultureInfo.InvariantCulture));
        Assert.Equal(0, Convert.ToInt64(await c.EscalarAsync("SELECT COUNT(*) FROM prueba_venta"), CultureInfo.InvariantCulture));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT684_4_una_parte_justo_en_el_tope_ya_guardada_no_rechaza_el_cierre_por_tope()
    {
        var (c, token, servidor) = await AbrirAsync(MySql, RutaDeMigracionesDelProducto, 1);
        await using var _c = c;
        using var _s = servidor;
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync(HttpMethod.Put, $"linea-base/{Linea}/partes/1", token, Parte(1, ConFilas(5000)))).Estado);
        _ = await c.EjecutarSqlAsync("UPDATE syn_linea_base_parte SET contenido = '" + ConFilas(5000) + "' WHERE numero = 1");

        var cierre = await c.ConTokenAsync($"linea-base/{Linea}/cerrar", token, "{}");

        // El módulo de prueba no puede cargar `{"filas":…}` (no es un arreglo): lo que importa es que no se rechace por el tope.
        Assert.DoesNotContain("parte_excede_el_tope", cierre.Cuerpo.ToString(), StringComparison.Ordinal);
    }
}
