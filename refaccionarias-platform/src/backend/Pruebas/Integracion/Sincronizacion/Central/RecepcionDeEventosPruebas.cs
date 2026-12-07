using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-411 (SYN-02): recepción de lotes en el central, con un enlace de prueba que llama directo a <c>POST /eventos</c>. Criterios 3, 4, 6 (época),
/// 8 (carrera de dos lotes iguales) y 9 (resumen normalizado). Literales propios (L4); datos ficticios.
/// </summary>
public sealed class RecepcionDeEventosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Organizacion = "00000000-0000-7000-8000-00000000f001";
    private const string Empresa = "00000000-0000-7000-8000-00000000f002";
    private const string Sucursal = "00000000-0000-7000-8000-00000000f003";
    private const string OtraSucursal = "00000000-0000-7000-8000-00000000f004";
    private static readonly Guid S1 = Guid.Parse(Sucursal);

    private static string Id(long secuencia, int variante = 0) =>
        "00000000-0000-7000-" + (0x8000 + variante).ToString("x4", CultureInfo.InvariantCulture) + "-" + secuencia.ToString("x12", CultureInfo.InvariantCulture);

    private static string Sobre(long secuencia, string sucursal = Sucursal, string datos = "{\"importe\":2417.63}", int epoca = 1, int variante = 0) =>
        "{\"id\":\"" + Id(secuencia, variante) + "\",\"tipo\":\"pruebab.evento.ficticio\",\"version\":1,\"organizacionId\":\"" + Organizacion + "\",\"empresaId\":\"" + Empresa
        + "\",\"sucursalId\":\"" + sucursal + "\",\"dispositivoId\":null,\"usuarioId\":null,\"operacionId\":null,\"epoca\":" + epoca.ToString(CultureInfo.InvariantCulture)
        + ",\"secuencia\":" + secuencia.ToString(CultureInfo.InvariantCulture) + ",\"ocurrio\":\"2026-11-30T11:00:00.000Z\",\"datos\":" + datos + "}";

    private static string Lote(long desde, int cuantos, Func<long, string>? sobre = null, int epoca = 1) =>
        "{\"epoca\":" + epoca.ToString(CultureInfo.InvariantCulture) + ",\"desde\":" + desde.ToString(CultureInfo.InvariantCulture) + ",\"eventos\":["
        + string.Join(",", Enumerable.Range(0, cuantos).Select(i => (sobre ?? (s => Sobre(s)))(desde + i))) + "]}";

    private static async Task<long> FilasAsync(EscenarioCentral c) => Convert.ToInt64(await c.EscalarAsync("SELECT COUNT(*) FROM syn_bandeja_entrada"), CultureInfo.InvariantCulture);

    [Fact(Timeout = 120_000)]
    public async Task IT411_3_CP_SYN_62_lote_con_hueco_responde_409_con_recibido_hasta_y_no_guarda_nada()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(S1);
        using var _servidor = servidor;
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("eventos", token, Lote(1, 5))).Estado);

        var hueco = await c.ConTokenAsync("eventos", token, Lote(7, 3));

        Assert.Equal(HttpStatusCode.Conflict, hueco.Estado);
        Assert.Equal("syn.lote.hueco", hueco.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(5, hueco.Cuerpo.GetProperty("recibidoHasta").GetInt64());
        Assert.Equal(5, await FilasAsync(c));
        var siguiente = await c.ConTokenAsync("eventos", token, Lote(6, 4));
        Assert.Equal(HttpStatusCode.OK, siguiente.Estado);
        Assert.Equal(9, siguiente.Cuerpo.GetProperty("recibidoHasta").GetInt64());
        Assert.Equal(0, siguiente.Cuerpo.GetProperty("purgableHasta").GetInt64());
    }

    [Fact(Timeout = 120_000)]
    public async Task IT411_4_PS_55_un_evento_de_otra_sucursal_rechaza_el_lote_completo_y_deja_alerta()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(S1);
        using var _servidor = servidor;

        var r = await c.ConTokenAsync("eventos", token, Lote(1, 10, s => Sobre(s, s == 7 ? OtraSucursal : Sucursal)));

        Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
        Assert.Equal("syn.enlace.identidad_distinta", r.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(0, await FilasAsync(c));
        Assert.Equal(1L, Convert.ToInt64(await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace' AND accion = 'alerta_identidad'"), CultureInfo.InvariantCulture));
        Assert.Equal("alerta_identidad", await c.EscalarAsync($"SELECT alerta FROM syn_estado_sucursal WHERE sucursal_id = UUID_TO_BIN('{Sucursal}')"));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT411_5_misma_secuencia_con_otro_id_responde_409_secuencia_usada_y_alerta()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(S1);
        using var _servidor = servidor;
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("eventos", token, Lote(1, 4))).Estado);

        var otro = await c.ConTokenAsync("eventos", token, Lote(3, 4, s => Sobre(s, variante: 1)));
        var otroContenido = await c.ConTokenAsync("eventos", token, Lote(4, 1, s => Sobre(s, datos: "{\"importe\":9999.01}")));

        Assert.Equal(HttpStatusCode.Conflict, otro.Estado);
        Assert.Equal("syn.lote.secuencia_usada", otro.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal("syn.lote.secuencia_usada", otroContenido.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(4, await FilasAsync(c));
        Assert.Equal(2L, Convert.ToInt64(await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'alerta_secuencia'"), CultureInfo.InvariantCulture));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT411_6_lote_de_otra_epoca_responde_409_con_la_epoca_vigente()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(S1);
        using var _servidor = servidor;

        var r = await c.ConTokenAsync("eventos", token, Lote(1, 2, s => Sobre(s, epoca: 2), epoca: 2));

        Assert.Equal(HttpStatusCode.Conflict, r.Estado);
        Assert.Equal("syn.lote.epoca", r.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(1, r.Cuerpo.GetProperty("epocaVigente").GetInt32());
        Assert.Equal(0, await FilasAsync(c));
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.ConTokenAsync("eventos", "token-que-no-existe", Lote(1, 1))).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task IT411_8_el_mismo_lote_en_dos_peticiones_simultaneas_se_guarda_una_sola_vez()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(S1);
        using var _servidor = servidor;
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("eventos", token, Lote(1, 5))).Estado);

        // Barrera: la prueba retiene la fila de la sucursal; las dos peticiones esperan en la base y se sueltan juntas.
        await using var retencion = new MySqlConnection(c.Cadena);
        await retencion.OpenAsync();
        var transaccion = await retencion.BeginTransactionAsync();
        await using (var bloqueo = new MySqlCommand($"SELECT recibido_hasta FROM syn_estado_sucursal WHERE sucursal_id = UUID_TO_BIN('{Sucursal}') FOR UPDATE", retencion, transaccion))
        {
            _ = await bloqueo.ExecuteScalarAsync();
        }

        var lote = Lote(6, 10);
        var a = c.ConTokenAsync("eventos", token, lote);
        var b = c.ConTokenAsync("eventos", token, lote);
        var limite = DateTime.UtcNow.AddSeconds(15);
        while (Convert.ToInt64(
                   await c.EscalarAsync(
                       // Sesiones de esta base detenidas en una consulta (la cuenta de la base no ve information_schema.innodb_trx de otras sesiones).
                       "SELECT COUNT(*) FROM information_schema.processlist p WHERE p.db = DATABASE() AND p.id <> CONNECTION_ID() AND p.command = 'Query' AND p.time >= 1"),
                   CultureInfo.InvariantCulture) < 2)
        {
            Assert.True(DateTime.UtcNow < limite, "Las dos peticiones no llegaron a esperar la fila de la sucursal.");
            Assert.False(a.IsCompleted || b.IsCompleted, "Una petición terminó sin esperar la fila de la sucursal.");
            await Task.Delay(20);
        }

        await transaccion.CommitAsync();
        var resultados = await Task.WhenAll(a, b);

        Assert.All(resultados, r => Assert.Equal(HttpStatusCode.OK, r.Estado));
        Assert.All(resultados, r => Assert.Equal(15, r.Cuerpo.GetProperty("recibidoHasta").GetInt64()));
        Assert.Equal(15, await FilasAsync(c));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT411_9_un_cuerpo_con_las_claves_en_otro_orden_se_confirma_como_el_mismo_evento()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(S1);
        using var _servidor = servidor;
        Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("eventos", token, Lote(1, 1, s => Sobre(s, datos: "{\"zeta\":\"ultima\",\"alfa\":2417.63,\"mm\":[1,2]}")))).Estado);

        var reordenado = await c.ConTokenAsync("eventos", token, Lote(1, 1, s => Sobre(s, datos: "{\"mm\":[1,2],\"alfa\":2417.63,\"zeta\":\"ultima\"}")));

        Assert.Equal(HttpStatusCode.OK, reordenado.Estado);
        Assert.Equal(1, reordenado.Cuerpo.GetProperty("recibidoHasta").GetInt64());
        Assert.Equal(1, await FilasAsync(c));
        Assert.Equal(0L, Convert.ToInt64(await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'alerta_secuencia'"), CultureInfo.InvariantCulture));
    }
}
