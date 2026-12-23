using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>
/// IT-801 (SPEC-COM-001 §5.1; BR-COM-002, BR-INV-001): cancelar o cerrar una compra a la vez que se recibe, y dos cancelaciones a la vez. Las dos peticiones esperan el mismo bloqueo de la
/// compra (<c>RetenerLaCompraAsync</c>) y se sueltan juntas; en cada vuelta cambia cuál se lanzó primero, aunque quién gana no se afirma. Se afirma el conjunto de resultados y los invariantes por
/// SQL: una compra cancelada nunca tiene recepciones ni entradas de inventario, y nunca hay una recepción sin su movimiento ni un movimiento sin su recepción. Tras cada carrera, una acción en
/// serie con la versión vigente comprueba la guarda que corresponde al estado final. Códigos con literales propios (L4); datos ficticios.
/// </summary>
public sealed class CancelarYRecibirALaVezPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const int Vueltas = 4;

    private Task<MarcoDeCompras> MarcoAsync() => MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static Task<RespuestaHttp> CancelarAsync(MarcoDeCompras m, string compra, int version) =>
        m.E.PublicarAsync($"/api/v1/com/compras/{compra}/cancelar", m.Admin, new { motivo = "Error de captura", version });

    private static Task<RespuestaHttp> CerrarAsync(MarcoDeCompras m, string compra, int version) =>
        m.E.PublicarAsync($"/api/v1/com/compras/{compra}/cerrar", m.Admin, new { motivo = "El proveedor ya no surte", version });

    private static Task<RespuestaHttp> RecibirAsync(MarcoDeCompras m, string compra, string linea, decimal cantidad) =>
        m.RecibirAsync(m.Admin, compra, MarcoDeCompras.CuerpoDeRecepcion(Guid.CreateVersion7(), linea, cantidad), Guid.NewGuid().ToString());

    private static Task<string> EstadoAsync(MarcoDeCompras m, string compra) =>
        m.E.ConsultarEscalarAsync<string>($"SELECT estado FROM com_compra WHERE id = UUID_TO_BIN('{compra}')");

    private static Task<long> RecepcionesAsync(MarcoDeCompras m, string compra) => m.E.ContarAsync("com_recepcion", $"compra_id = UUID_TO_BIN('{compra}')");

    private static Task<long> MovimientosDeRecepcionAsync(MarcoDeCompras m) => m.E.ContarAsync("inv_movimiento", "origen_tipo = 'com.recepcion_linea'");

    /// <summary>Nunca una recepción sin su movimiento de entrada ni un movimiento sin su recepción (a partir de los movimientos que ya había al empezar).</summary>
    private static async Task AssertRecepcionesYMovimientosCuadranAsync(MarcoDeCompras m, long movimientosAlEmpezar) =>
        Assert.Equal(await m.E.ContarAsync("com_recepcion_linea"), await MovimientosDeRecepcionAsync(m) - movimientosAlEmpezar);

    /// <summary>
    /// Retiene el bloqueo de la compra, lanza las dos operaciones (la segunda un poco después de la primera) y comprueba que las dos esperan; al soltar el bloqueo compiten.
    /// Devuelve las respuestas en el orden de los argumentos, no en el de llegada.
    /// </summary>
    private static async Task<(RespuestaHttp A, RespuestaHttp B)> EsperandoElBloqueoAsync(MarcoDeCompras m, string compra, Func<Task<RespuestaHttp>> a, Func<Task<RespuestaHttp>> b, bool aPrimero)
    {
        Task<RespuestaHttp>[] pendientes = [];
        await m.RetenerLaCompraAsync(compra, async () =>
        {
            Task<RespuestaHttp> ta, tb;
            if (aPrimero)
            {
                ta = a();
                await Task.Delay(400);
                tb = b();
            }
            else
            {
                tb = b();
                await Task.Delay(400);
                ta = a();
            }

            await Task.Delay(800);
            pendientes = [ta, tb];
            Assert.All(pendientes, t => Assert.False(t.IsCompleted, "Las dos operaciones deben esperar el bloqueo de la compra."));
        });
        var r = await Task.WhenAll(pendientes);
        return (r[0], r[1]);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT801_1_cancelar_y_recibir_a_la_vez_dejan_una_cancelada_sin_entradas_o_una_recibida_sin_cancelar()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        Assert.True((await e.EntradaAsync(m.Admin, m.Producto, m.Almacen, 10m, 100m)).EsCorrecto);
        var existencia = 10m;
        var previos = await MovimientosDeRecepcionAsync(m);
        for (var v = 0; v < Vueltas; v++)
        {
            var (compra, linea) = await m.CompraAsync(10m, 7.31m + v, $"FAC-IT801-1-{v}");
            var version = await m.VersionDeCompraAsync(compra);
            var (cancelar, recibir) = await EsperandoElBloqueoAsync(m, compra, () => CancelarAsync(m, compra, version), () => RecibirAsync(m, compra, linea, 4m), aPrimero: v % 2 == 0);

            Assert.Equal(1, new[] { cancelar, recibir }.Count(r => r.Estado is HttpStatusCode.OK or HttpStatusCode.Created));
            if (cancelar.Estado == HttpStatusCode.OK)
            {
                // Ganó la cancelación: la recepción se rechaza y no queda entrada alguna.
                Assert.Equal("com.compra.cancelada", recibir.Codigo);
                Assert.Equal("cancelada", await EstadoAsync(m, compra));
                Assert.Equal(0, await RecepcionesAsync(m, compra));
            }
            else
            {
                // Ganó la recepción: la compra no se cancela (versión vieja o recepciones previas) y la entrada quedó registrada una sola vez.
                Assert.Equal(HttpStatusCode.Created, recibir.Estado);
                Assert.Contains(cancelar.Codigo, new[] { "com.compra.con_recepciones", "core.version_obsoleta" });
                Assert.NotEqual("cancelada", await EstadoAsync(m, compra));
                Assert.Equal(1, await RecepcionesAsync(m, compra));
                existencia += 4m;

                // Con la versión vigente, la guarda que habla es la de las recepciones previas.
                var otra = await CancelarAsync(m, compra, await m.VersionDeCompraAsync(compra));
                Assert.Equal("com.compra.con_recepciones", otra.Codigo);
            }

            if (cancelar.Estado == HttpStatusCode.OK)
            {
                // Cancelada, la compra no recibe ni siquiera en serie.
                Assert.Equal("com.compra.cancelada", (await RecibirAsync(m, compra, linea, 1m)).Codigo);
                Assert.Equal(0, await RecepcionesAsync(m, compra));
            }

            Assert.Equal(existencia, await e.ExistenciaAsync(m.Producto, m.Almacen));
            await AssertRecepcionesYMovimientosCuadranAsync(m, previos);
        }

        Assert.Equal(0, await e.ContarAsync("com_compra", "estado = 'cancelada' AND id IN (SELECT compra_id FROM com_recepcion)"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task IT801_2_cerrar_y_recibir_a_la_vez_nunca_dejan_una_recepcion_sin_su_entrada()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        Assert.True((await e.EntradaAsync(m.Admin, m.Producto, m.Almacen, 10m, 100m)).EsCorrecto);
        var existencia = 10m;
        var previos = await MovimientosDeRecepcionAsync(m);
        for (var v = 0; v < Vueltas; v++)
        {
            // Cerrar solo cabe en una compra parcial: se recibe una parte antes y se compite por el resto.
            var (compra, linea) = await m.CompraAsync(10m, 6.17m + v, $"FAC-IT801-2-{v}");
            Assert.Equal(HttpStatusCode.Created, (await RecibirAsync(m, compra, linea, 4m)).Estado);
            existencia += 4m;
            var version = await m.VersionDeCompraAsync(compra);
            var (cerrar, recibir) = await EsperandoElBloqueoAsync(m, compra, () => CerrarAsync(m, compra, version), () => RecibirAsync(m, compra, linea, 3m), aPrimero: v % 2 == 0);

            if (recibir.Estado == HttpStatusCode.Created)
            {
                existencia += 3m;
                Assert.Equal(2, await RecepcionesAsync(m, compra));
                Assert.True(cerrar.Estado == HttpStatusCode.OK || cerrar.Codigo == "core.version_obsoleta", cerrar.Texto);
            }
            else
            {
                // Ganó el cierre: la recepción se rechaza y la compra queda con su única recepción.
                Assert.Equal(HttpStatusCode.OK, cerrar.Estado);
                Assert.Equal("com.compra.cerrada", recibir.Codigo);
                Assert.Equal(1, await RecepcionesAsync(m, compra));
            }

            // Cerrada (si hizo falta, con la versión vigente), la compra no admite más recepciones.
            if (await EstadoAsync(m, compra) != "cerrada")
            {
                var cierre = await CerrarAsync(m, compra, await m.VersionDeCompraAsync(compra));
                Assert.True(cierre.Estado == HttpStatusCode.OK, cierre.Texto);
            }

            Assert.Equal("com.compra.cerrada", (await RecibirAsync(m, compra, linea, 1m)).Codigo);
            Assert.Equal(existencia, await e.ExistenciaAsync(m.Producto, m.Almacen));
            await AssertRecepcionesYMovimientosCuadranAsync(m, previos);
        }

        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 240_000)]
    public async Task IT801_3_dos_cancelaciones_a_la_vez_dejan_una_sola_y_una_sola_bitacora()
    {
        var m = await MarcoAsync();
        using var e = m.E;
        for (var v = 0; v < Vueltas; v++)
        {
            var (compra, _) = await m.CompraAsync(5m, 3.19m + v, $"FAC-IT801-3-{v}");
            var version = await m.VersionDeCompraAsync(compra);
            var (uno, otro) = await EsperandoElBloqueoAsync(m, compra, () => CancelarAsync(m, compra, version), () => CancelarAsync(m, compra, version), aPrimero: true);

            var r = new[] { uno, otro };
            Assert.Equal(1, r.Count(q => q.Estado == HttpStatusCode.OK));
            var perdedora = r.Single(q => q.Estado != HttpStatusCode.OK);
            Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (perdedora.Estado, perdedora.Codigo));
            Assert.Equal("cancelada", await EstadoAsync(m, compra));
            Assert.Equal(v + 1, await e.ContarAsync("core_bitacora", "entidad = 'com_compra' AND accion = 'cancelar'"));
            Assert.Equal(v + 1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'com.compra.cancelada'"));

            // Cancelada, con la versión vigente otra cancelación no es válida en ese estado.
            Assert.Equal("com.compra.transicion_invalida", (await CancelarAsync(m, compra, await m.VersionDeCompraAsync(compra))).Codigo);
        }

        Assert.Equal(Vueltas, await e.ContarAsync("core_bitacora", "entidad = 'com_compra' AND accion = 'cancelar'"));
        Assert.Equal(0, await e.ContarAsync("com_recepcion"));
    }
}
