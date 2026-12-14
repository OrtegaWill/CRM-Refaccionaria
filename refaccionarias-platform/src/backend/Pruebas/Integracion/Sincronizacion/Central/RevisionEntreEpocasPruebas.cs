using System.Globalization;
using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;
using static Plataforma.Pruebas.Integracion.Sincronizacion.Central.ArnesDeAplicacion;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-642 (SPEC-SYN-002 §8.3 punto 5 y §8.9): la época nueva empieza en la secuencia 1, así que el orden de «va detrás» es (época, secuencia), en la
/// vuelta de aplicación y al reintentar desde la cola. La época de una revisión sale de los eventos de SU sucursal. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class RevisionEntreEpocasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>Identificador de evento propio por época y secuencia (el del arnés repetiría el id entre épocas).</summary>
    private static Guid IdEntreEpocas(Guid sucursal, int epoca, long secuencia) => G((epoca * 1000L) + secuencia, sucursal == S1 ? 0xe42 : 0xe43);

    private static string Sobre(Guid sucursal, int epoca, long secuencia, EventoDePrueba e) =>
        "{\"id\":\"" + IdEntreEpocas(sucursal, epoca, secuencia) + "\",\"tipo\":\"" + e.Tipo + "\",\"version\":1,\"organizacionId\":\"" + EscenarioDeSesion.OrganizacionId
        + "\",\"empresaId\":\"" + EscenarioDeSesion.EmpresaId + "\",\"sucursalId\":\"" + sucursal + "\",\"dispositivoId\":null,\"usuarioId\":null,\"operacionId\":\"" + e.Operacion
        + "\",\"epoca\":" + epoca.ToString(CultureInfo.InvariantCulture) + ",\"secuencia\":" + secuencia.ToString(CultureInfo.InvariantCulture)
        + ",\"ocurrio\":\"2026-11-30T11:00:00.000Z\",\"datos\":" + e.Datos + "}";

    private static async Task EnviarEnEpocaAsync(EscenarioCentral c, string token, Guid sucursal, int epoca, long desde, IReadOnlyList<EventoDePrueba> eventos)
    {
        var lote = "{\"epoca\":" + epoca.ToString(CultureInfo.InvariantCulture) + ",\"desde\":" + desde.ToString(CultureInfo.InvariantCulture) + ",\"eventos\":["
            + string.Join(",", eventos.Select((e, i) => Sobre(sucursal, epoca, desde + i, e))) + "]}";
        var r = await c.ConTokenAsync("eventos", token, lote);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    private static Task<string?> EstadoEnEpocaAsync(EscenarioCentral c, int epoca, long secuencia) =>
        TextoAsync(c, $"SELECT estado FROM syn_bandeja_entrada WHERE id = UUID_TO_BIN('{IdEntreEpocas(S1, epoca, secuencia)}')");

    /// <summary>Época 1: operaciones 1 a 5; la 5 toca el documento <paramref name="d"/>, que falla, y queda en revisión (primera secuencia 5).</summary>
    private static async Task EpocaUnoConLaCincoDetenidaAsync(EscenarioCentral c, EstadoDeAplicacionDePrueba e, string token, Guid d)
    {
        e.DocumentosQueFallan[d] = true;
        await EnviarEnEpocaAsync(c, token, S1, 1, 1, [Linea(1, G(201)), Linea(2, G(202)), Linea(3, G(203)), Linea(4, G(204)), Linea(5, d)]);
        Assert.Equal(4, (await c.AplicarAsync(S1)).Aplicadas);
        Assert.Equal("enRevision/error", await RevisionAsync(c, 5));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT642_1_4_la_operacion_de_la_epoca_nueva_va_detras_de_la_detenida_de_la_anterior_y_la_que_no_comparte_claves_se_aplica()
    {
        var (c, e, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        var d = G(205);
        await EpocaUnoConLaCincoDetenidaAsync(c, e, token, d);

        // Restaurado el respaldo, la época 2 empieza en 1: la 21 toca el mismo documento (secuencia menor que la 5) y la 22 otro.
        _ = e.DocumentosQueFallan.TryRemove(d, out _);
        await EnviarEnEpocaAsync(c, token, S1, 2, 1, [Linea(21, d, "11.11"), Linea(22, G(222))]);

        var vuelta = await c.AplicarAsync(S1);

        Assert.Equal((1, 1), (vuelta.Aplicadas, vuelta.Detenidas));
        Assert.Equal("enEspera/detras", await RevisionAsync(c, 21));
        Assert.Equal("enEspera", await EstadoEnEpocaAsync(c, 2, 1));
        Assert.Equal("aplicado", await EstadoEnEpocaAsync(c, 2, 2));
        Assert.Equal(1, await NumeroAsync(c,
            $"SELECT COUNT(*) FROM syn_revision r JOIN syn_revision b ON b.id = r.detras_de WHERE r.operacion_id = UUID_TO_BIN('{G(21, 0xa01)}') AND b.operacion_id = UUID_TO_BIN('{G(5, 0xa01)}')"));
        Assert.Equal(0, await NumeroAsync(c, $"SELECT COUNT(*) FROM prueba_linea WHERE documento_id = UUID_TO_BIN('{d}')"));

        // Al reintentar la 5, se aplica ella y luego la 21 detrás.
        var resuelta = await c.ResolverAsync(await IdDeRevisionAsync(c, 5), "reintentar", Nota);
        Assert.True(resuelta.EsCorrecto, resuelta.Error?.Codigo);
        Assert.Equal("cerrada/detras", await RevisionAsync(c, 21));
        Assert.Equal("aplicado", await EstadoEnEpocaAsync(c, 2, 1));
        Assert.Equal([1L, 2, 3, 4, 2, 5, 1], e.Orden);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT642_2_reintentar_desde_la_cola_la_de_la_epoca_nueva_no_se_salta_a_la_detenida_de_la_anterior()
    {
        var (c, e, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        var d = G(305);
        await EpocaUnoConLaCincoDetenidaAsync(c, e, token, d);
        await EnviarEnEpocaAsync(c, token, S1, 2, 1, [Linea(21, d, "11.11")]);
        _ = await c.AplicarAsync(S1);
        Assert.Equal("enEspera/detras", await RevisionAsync(c, 21));

        // La persona reintenta la 21 con la 5 aún detenida: sigue detrás.
        _ = e.DocumentosQueFallan.TryRemove(d, out _);
        var resuelta = await c.ResolverAsync(await IdDeRevisionAsync(c, 21), "reintentar", Nota);

        Assert.True(resuelta.EsCorrecto, resuelta.Error?.Codigo);
        Assert.Equal("enEspera/detras", await RevisionAsync(c, 21));
        Assert.Equal("enEspera", await EstadoEnEpocaAsync(c, 2, 1));
        Assert.Equal("enRevision/error", await RevisionAsync(c, 5));
        Assert.Equal(0, await NumeroAsync(c, $"SELECT COUNT(*) FROM prueba_linea WHERE documento_id = UUID_TO_BIN('{d}')"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT642_3_5_una_revision_de_la_epoca_nueva_no_detiene_a_una_anterior_aunque_otra_sucursal_tenga_esa_operacion_en_su_epoca_uno()
    {
        var (c, e, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        var (_, tokenOtra, servidorOtra) = await c.EnlaceConTokenAsync(S2);
        using var _so = servidorOtra;
        var d = G(405);
        await EpocaUnoConLaCincoDetenidaAsync(c, e, token, d);

        // La 23 de la época 2 (primera secuencia 1) toca otro documento que falla y también el de la 5: queda abierta con las dos claves.
        var d2 = G(423);
        e.DocumentosQueFallan[d2] = true;
        await EnviarEnEpocaAsync(c, token, S1, 2, 1, [Linea(23, d2, "11.11"), Linea(23, d, "22.22")]);
        _ = await c.AplicarAsync(S1);
        Assert.NotNull(await RevisionAsync(c, 23));

        // La otra sucursal (ficticia) trae la misma operación en su época 1: no cambia la época de la revisión de esta.
        await EnviarEnEpocaAsync(c, tokenOtra, S2, 1, 1, [Linea(23, G(499), "33.33")]);

        // Reintentar la 5 (época 1): la 23 de la época 2 es posterior y no la detiene.
        _ = e.DocumentosQueFallan.TryRemove(d, out _);
        var resuelta = await c.ResolverAsync(await IdDeRevisionAsync(c, 5), "reintentar", Nota);

        Assert.True(resuelta.EsCorrecto, resuelta.Error?.Codigo);
        Assert.Equal("cerrada/error", await RevisionAsync(c, 5));
        Assert.Equal("aplicado", await EstadoEnEpocaAsync(c, 1, 5));
        Assert.Equal(1, await NumeroAsync(c, $"SELECT COUNT(*) FROM prueba_linea WHERE documento_id = UUID_TO_BIN('{d}')"));
        Assert.Equal("enRevision/error", await RevisionAsync(c, 23));
    }
}
