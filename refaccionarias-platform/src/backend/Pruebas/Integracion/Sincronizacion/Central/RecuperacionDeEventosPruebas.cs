using System.Globalization;
using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-643 (SPEC-SYN-002 §8.9 punto 3; parte de CP-SYN-68): el central entrega lo que la sucursal perdió al restaurar un respaldo con
/// <c>GET /api/v1/syn/enlace/recuperacion</c>. Solo de la sucursal y la empresa del token, posterior al corte y de épocas menores que la vigente,
/// en orden, en páginas sin saltos ni repetidos, sin cambiar nada. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class RecuperacionDeEventosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Organizacion = "00000000-0000-7000-8000-00000000f001";
    private const string Empresa = "00000000-0000-7000-8000-00000000f002";
    private const string Sucursal = "00000000-0000-7000-8000-00000000f003";
    private const string OtraSucursal = "00000000-0000-7000-8000-00000000f004";
    private static readonly Guid S1 = Guid.Parse(Sucursal);

    private static string Id(int epoca, long secuencia, int variante = 0) =>
        "00000000-0000-7643-" + (0x8000 + (variante * 16) + epoca).ToString("x4", CultureInfo.InvariantCulture) + "-" + secuencia.ToString("x12", CultureInfo.InvariantCulture);

    /// <summary>Un evento ya recibido por el central, escrito directo en su bandeja de entrada (el estado y el tamaño los fija la prueba).</summary>
    private static Task<int> RecibidoAsync(
        EscenarioCentral c, int epoca, long secuencia, string estado = "recibido", string? datos = null, string sucursal = Sucursal, string empresa = Empresa, int variante = 0) =>
        c.EjecutarSqlAsync(
            "INSERT INTO syn_bandeja_entrada (id, organizacion_id, empresa_id, sucursal_id, epoca, secuencia, operacion_id, tipo, version_tipo, cuerpo, resumen, "
            + "ocurrio_en, usuario_id, dispositivo_id, recibido_en, estado) VALUES ("
            + $"UUID_TO_BIN('{Id(epoca, secuencia, variante)}'), UUID_TO_BIN('{Organizacion}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), "
            + $"{epoca.ToString(CultureInfo.InvariantCulture)}, {secuencia.ToString(CultureInfo.InvariantCulture)}, NULL, 'pruebar.evento.ficticio', 1, "
            + $"'{datos ?? "{\"importe\":2417.63}"}', UNHEX(SHA2('{Id(epoca, secuencia, variante)}', 256)), '2026-11-30 11:00:00.000', NULL, NULL, '2026-11-30 11:00:01.000', '{estado}')");

    private static string Latido(int epoca) =>
        "{\"epoca\":" + epoca.ToString(CultureInfo.InvariantCulture)
        + ",\"version\":\"1.0.0\",\"secuenciaActual\":0,\"pendientes\":0,\"versiones\":[],\"reloj\":\"2026-11-30T12:00:00Z\",\"disco\":null,\"respaldo\":null}";

    /// <summary>Sube la época vigente del enlace hasta <paramref name="hasta"/>, una por una, como lo haría el latido tras cada restauración.</summary>
    private static async Task EpocaAsync(EscenarioCentral c, string token, int hasta)
    {
        for (var e = 2; e <= hasta; e++)
        {
            Assert.Equal(HttpStatusCode.OK, (await c.ConTokenAsync("latido", token, Latido(e))).Estado);
        }
    }

    private static Task<(HttpStatusCode Estado, string Texto, JsonElement Cuerpo)> PedirAsync(EscenarioCentral c, string token, string consulta) =>
        c.ConTokenAsync(HttpMethod.Get, "recuperacion?" + consulta, token, "{}");

    private static (int Epoca, long Secuencia) Posicion(JsonElement sobre) => (sobre.GetProperty("epoca").GetInt32(), sobre.GetProperty("secuencia").GetInt64());

    /// <summary>Recorre todas las páginas desde el corte; devuelve las posiciones entregadas y el tamaño de cada página.</summary>
    private static async Task<(List<(int Epoca, long Secuencia)> Posiciones, List<int> Paginas)> TodoAsync(EscenarioCentral c, string token, int epoca, long secuencia, string extra = "")
    {
        var posiciones = new List<(int, long)>();
        var paginas = new List<int>();
        for (var vuelta = 0; vuelta < 50; vuelta++)
        {
            var r = await PedirAsync(c, token, $"epoca={epoca.ToString(CultureInfo.InvariantCulture)}&secuencia={secuencia.ToString(CultureInfo.InvariantCulture)}{extra}");
            Assert.Equal(HttpStatusCode.OK, r.Estado);
            var eventos = r.Cuerpo.GetProperty("eventos").EnumerateArray().Select(Posicion).ToList();
            posiciones.AddRange(eventos);
            paginas.Add(eventos.Count);
            var siguiente = r.Cuerpo.GetProperty("siguiente");
            if (siguiente.ValueKind == JsonValueKind.Null)
            {
                return (posiciones, paginas);
            }

            Assert.Equal(eventos[^1], (siguiente.GetProperty("epoca").GetInt32(), siguiente.GetProperty("secuencia").GetInt64()));
            (epoca, secuencia) = (siguiente.GetProperty("epoca").GetInt32(), siguiente.GetProperty("secuencia").GetInt64());
        }

        throw new InvalidOperationException("La recuperación no terminó en 50 páginas.");
    }

    private static readonly (int, long)[] Esperados = [(1, 4), (1, 5), (1, 6), (2, 1), (2, 2), (2, 3)];

    /// <summary>Épocas 1 (6 eventos) y 2 (3 eventos), vigente 3 (2 eventos), más ruido de otra sucursal y de otra empresa después del corte.</summary>
    private static async Task<string> SembrarAsync(EscenarioCentral c)
    {
        var (_, token, servidor) = await c.EnlaceConTokenAsync(S1);
        servidor.Dispose();
        await EpocaAsync(c, token, 3);
        var estados = new[] { "recibido", "aplicado", "enEspera", "enRevision", "descartado", "recibido" };
        for (var s = 1; s <= 6; s++)
        {
            _ = await RecibidoAsync(c, 1, s, estados[s - 1]);
        }

        for (var s = 1; s <= 3; s++)
        {
            _ = await RecibidoAsync(c, 2, s, s == 2 ? "descartado" : "aplicado");
        }

        _ = await RecibidoAsync(c, 3, 1);
        _ = await RecibidoAsync(c, 3, 2);
        _ = await RecibidoAsync(c, 1, 5, sucursal: OtraSucursal, variante: 1);
        _ = await RecibidoAsync(c, 2, 2, sucursal: OtraSucursal, variante: 1);
        _ = await RecibidoAsync(c, 1, 100, empresa: EscenarioDeSesion.OtraEmpresaId.ToString(), variante: 2);
        return token;
    }

    [Fact(Timeout = 120_000)]
    public async Task IT643_1_entrega_solo_lo_de_su_sucursal_posterior_al_corte_y_de_epocas_anteriores_en_orden_sin_cambiar_nada()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await SembrarAsync(c);
        const string Foto = "SELECT CONCAT((SELECT GROUP_CONCAT(CONCAT(epoca, ':', secuencia, ':', estado, ':', COALESCE(aplicado_en, '-')) ORDER BY id) FROM syn_bandeja_entrada), '|', "
            + "(SELECT GROUP_CONCAT(CONCAT(epoca, ':', recibido_hasta, ':', aplicado_hasta, ':', purgable_hasta, ':', actualizado_en)) FROM syn_estado_sucursal), '|', "
            + "(SELECT COUNT(*) FROM core_bitacora))";
        var antes = await c.EscalarAsync(Foto);

        var r = await PedirAsync(c, token, "epoca=1&secuencia=3");

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var eventos = r.Cuerpo.GetProperty("eventos").EnumerateArray().ToList();
        Assert.Equal(Esperados, eventos.Select(Posicion).ToArray());
        Assert.Equal(JsonValueKind.Null, r.Cuerpo.GetProperty("siguiente").ValueKind);
        Assert.All(eventos, e =>
        {
            Assert.Equal(Sucursal, e.GetProperty("sucursalId").GetString());
            Assert.Equal(Empresa, e.GetProperty("empresaId").GetString());
            Assert.Equal(Organizacion, e.GetProperty("organizacionId").GetString());
            Assert.Equal("pruebar.evento.ficticio", e.GetProperty("tipo").GetString());
            Assert.Equal(1, e.GetProperty("version").GetInt32());
            Assert.Equal(2417.63m, e.GetProperty("datos").GetProperty("importe").GetDecimal());
            Assert.Equal(Id(e.GetProperty("epoca").GetInt32(), e.GetProperty("secuencia").GetInt64()), e.GetProperty("id").GetString());
        });
        Assert.Equal(antes, await c.EscalarAsync(Foto));

        // El corte en la última de una época: sigue en la siguiente época, sin la vigente.
        var desdeEpoca2 = await PedirAsync(c, token, "epoca=1&secuencia=6");
        Assert.Equal(Esperados[3..], desdeEpoca2.Cuerpo.GetProperty("eventos").EnumerateArray().Select(Posicion).ToArray());
        var nada = await PedirAsync(c, token, "epoca=2&secuencia=3");
        Assert.Empty(nada.Cuerpo.GetProperty("eventos").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, nada.Cuerpo.GetProperty("siguiente").ValueKind);
    }

    [Fact(Timeout = 120_000)]
    public async Task IT643_2_las_paginas_no_saltan_ni_repiten_eventos_aunque_crucen_de_epoca()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await SembrarAsync(c);

        foreach (var limite in new[] { 1, 2, 4, 6 })
        {
            var (posiciones, paginas) = await TodoAsync(c, token, 1, 3, "&limite=" + limite.ToString(CultureInfo.InvariantCulture));

            Assert.Equal(Esperados, posiciones.ToArray());
            Assert.All(paginas, n => Assert.InRange(n, 0, limite));
        }

        // Página llena con eventos por entregar: siguiente nunca es nulo.
        var primera = await PedirAsync(c, token, "epoca=1&secuencia=0&limite=3");
        Assert.Equal(3, primera.Cuerpo.GetProperty("eventos").GetArrayLength());
        Assert.Equal(1, primera.Cuerpo.GetProperty("siguiente").GetProperty("epoca").GetInt32());
        Assert.Equal(3, primera.Cuerpo.GetProperty("siguiente").GetProperty("secuencia").GetInt64());
    }

    [Fact(Timeout = 120_000)]
    public async Task IT643_3_la_pagina_se_corta_por_bytes_y_un_evento_que_solo_pasa_el_tope_viaja_solo()
    {
        await using var c = await EscenarioCentral.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Sincronizacion:Enlace:BytesPorLote"] = "2000" });
        var (_, token, servidor) = await c.EnlaceConTokenAsync(S1);
        servidor.Dispose();
        await EpocaAsync(c, token, 2);
        var grande = "{\"relleno\":\"" + new string('x', 3000) + "\"}";
        var mediano = "{\"relleno\":\"" + new string('y', 1200) + "\"}";
        _ = await RecibidoAsync(c, 1, 1);
        _ = await RecibidoAsync(c, 1, 2, datos: grande);
        _ = await RecibidoAsync(c, 1, 3, datos: mediano);
        _ = await RecibidoAsync(c, 1, 4, datos: mediano);
        _ = await RecibidoAsync(c, 1, 5);

        var (posiciones, paginas) = await TodoAsync(c, token, 1, 0);

        Assert.Equal(new (int, long)[] { (1, 1), (1, 2), (1, 3), (1, 4), (1, 5) }, posiciones.ToArray());
        Assert.Equal(new[] { 1, 1, 1, 2 }, paginas.ToArray());
    }

    [Fact(Timeout = 120_000)]
    public async Task IT643_D2_parametros_ausentes_o_epoca_no_menor_que_la_vigente_responden_422_sin_eventos()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await SembrarAsync(c);

        foreach (var consulta in new[] { "secuencia=0", "epoca=1", string.Empty, "epoca=3&secuencia=0", "epoca=4&secuencia=0", "epoca=0&secuencia=0", "epoca=1&secuencia=-1",
                     "epoca=1&secuencia=0&limite=0", "epoca=1&secuencia=0&limite=501" })
        {
            var r = await PedirAsync(c, token, consulta);

            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("syn.recuperacion.consulta_no_valida", r.Cuerpo.GetProperty("codigo").GetString());
            Assert.False(r.Cuerpo.TryGetProperty("eventos", out _), consulta);
            Assert.DoesNotContain("2417.63", r.Texto, StringComparison.Ordinal);
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task IT643_4_sin_token_o_con_el_enlace_suspendido_o_revocado_no_entrega_eventos()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (enlaceId, token, servidor) = await c.EnlaceConTokenAsync(S1);
        servidor.Dispose();
        await EpocaAsync(c, token, 2);
        _ = await RecibidoAsync(c, 1, 1);
        Assert.Equal(1, (await PedirAsync(c, token, "epoca=1&secuencia=0")).Cuerpo.GetProperty("eventos").GetArrayLength());

        using (var sinToken = new HttpRequestMessage(HttpMethod.Get, "/api/v1/syn/enlace/recuperacion?epoca=1&secuencia=0"))
        {
            using var respuesta = await c.Cliente.SendAsync(sinToken);
            Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
            Assert.DoesNotContain("2417.63", await respuesta.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        var falso = await PedirAsync(c, "token-que-no-existe", "epoca=1&secuencia=0");
        Assert.Equal(HttpStatusCode.Unauthorized, falso.Estado);
        Assert.DoesNotContain("2417.63", falso.Texto, StringComparison.Ordinal);

        Assert.True((await c.CambiarAsync("suspender", enlaceId)).EsCorrecto);
        var suspendido = await PedirAsync(c, token, "epoca=1&secuencia=0");
        Assert.Equal(HttpStatusCode.Forbidden, suspendido.Estado);
        Assert.Equal("syn.enlace.suspendido", suspendido.Cuerpo.GetProperty("codigo").GetString());
        Assert.DoesNotContain("2417.63", suspendido.Texto, StringComparison.Ordinal);

        Assert.True((await c.CambiarAsync("revocar", enlaceId)).EsCorrecto);
        var revocado = await PedirAsync(c, token, "epoca=1&secuencia=0");
        Assert.Contains(revocado.Estado, new[] { HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized });
        Assert.DoesNotContain("2417.63", revocado.Texto, StringComparison.Ordinal);
    }
}
