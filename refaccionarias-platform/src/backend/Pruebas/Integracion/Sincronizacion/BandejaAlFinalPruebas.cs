using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-036, SPEC-SYN-002 §13.1 y DEC-139: los eventos de una operación se escriben al final, justo antes de confirmar, de modo que el contador de la sucursal es siempre el
/// último bloqueo y una venta con piezas no se interbloquea con una de solo servicios.
/// </summary>
public sealed class BandejaAlFinalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string ConPiezas = "/api/v1/pruebab/venta-con-piezas";
    private const string DeServicios = "/api/v1/pruebab/venta-de-servicios";

    private Task<EscenarioDeSesion> EscenarioAsync(IReadOnlyDictionary<string, string?>? ajustes = null) =>
        EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes ?? EscenarioInventarios.Ajustes, [new ModuloDeMostradorDePrueba()]);

    private static Task<RespuestaHttp> VentaAsync(EscenarioDeSesion e, string token, string ruta, object cuerpo, string clave) =>
        e.EnviarAsync(HttpMethod.Post, ruta, token, cuerpo, EscenarioDeSesion.LaDeDesarrollo, [("Idempotency-Key", clave)]);

    private static async Task<(string Admin, string Almacen, string[] Productos)> MostradorAsync(EscenarioDeSesion e, int productos)
    {
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var unidad = await e.UnidadAsync(admin);
        var lista = new List<string>();
        for (var i = 0; i < productos; i++)
        {
            var producto = await e.ProductoAsync(admin, unidad, "MOS-" + i);
            Assert.True((await e.EntradaAsync(admin, producto, almacen, 1000m, 3m)).EsCorrecto);
            lista.Add(producto);
        }

        var serie = await e.PublicarAsync("/api/v1/core/series", admin, new { tipoDocumento = ModuloDeMostradorDePrueba.TipoDeFolio, prefijo = "V-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        return (admin, almacen, [.. lista]);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_IT036_1_ventas_con_piezas_y_de_solo_servicios_a_la_vez_terminan_todas_sin_interbloqueo()
    {
        const int Cajas = 6;
        const int VentasPorCaja = 25;
        using var e = await EscenarioAsync();
        var (admin, almacen, productos) = await MostradorAsync(e, Cajas);
        var eventosAntes = await e.ContarAsync("syn_bandeja_salida");

        // Seis cajas venden piezas (cada una su producto: solo las cruza el contador de la bandeja y el folio) y seis venden solo servicios, todas a la vez.
        var respuestas = (await Task.WhenAll(Enumerable.Range(0, Cajas * 2).Select(caja => Task.Run(async () =>
        {
            var propias = new List<RespuestaHttp>();
            for (var i = 0; i < VentasPorCaja; i++)
            {
                propias.Add(caja < Cajas
                    ? await VentaAsync(e, admin, ConPiezas, new { conceptoId = productos[caja], almacenId = almacen }, $"p-{caja}-{i}")
                    : await VentaAsync(e, admin, DeServicios, new { }, $"s-{caja}-{i}"));
            }

            return propias;
        })))).SelectMany(r => r).ToList();

        var rechazadas = respuestas.Where(r => r.Estado != HttpStatusCode.Created).Select(r => $"{(int)r.Estado} {r.Codigo}").GroupBy(t => t).Select(g => $"{g.Count()} x {g.Key}").ToList();
        Assert.True(rechazadas.Count == 0, "Operaciones que no terminaron: " + string.Join("; ", rechazadas));

        const int Ventas = Cajas * 2 * VentasPorCaja;
        Assert.Equal(Enumerable.Range(1, Ventas).Select(n => $"V-{n:D6}"), respuestas.Select(r => r.Propiedad("folio")!).Order());
        Assert.Equal(Ventas, await e.ContarAsync("syn_bandeja_salida", $"tipo = '{ModuloDeMostradorDePrueba.EventoDeVenta}'"));
        Assert.Equal(Cajas * VentasPorCaja, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        var total = await e.ContarAsync("syn_bandeja_salida");
        Assert.Equal(eventosAntes + Ventas + (Cajas * VentasPorCaja), total);
        Assert.Equal(total, await e.ConsultarEscalarAsync<long>("SELECT MAX(secuencia) FROM syn_bandeja_salida"));
        Assert.Equal(total, await e.ConsultarEscalarAsync<long>("SELECT ultima_secuencia FROM syn_bandeja_contador"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    /// <summary>
    /// Criterio 6: mide el tiempo de una operación. No afirma tiempos (dependen de la máquina): escribe las medidas en el archivo que indique la variable
    /// <c>IT036_MEDICION</c> y, sin ella, no corre.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task CP_IT036_6_medicion_del_tiempo_de_una_operacion()
    {
        if (Environment.GetEnvironmentVariable("IT036_MEDICION") is not { Length: > 0 } archivo)
        {
            return;
        }

        const int Muestras = 100;
        using var e = await EscenarioAsync();
        var (admin, almacen, productos) = await MostradorAsync(e, 6);
        var lineas = new List<string>();

        async Task MedirAsync(string nombre, Func<int, Task<RespuestaHttp>> venta)
        {
            for (var i = 0; i < 10; i++)
            {
                _ = await venta(-1 - i);
            }

            var tiempos = new List<double>();
            for (var i = 0; i < Muestras; i++)
            {
                var reloj = System.Diagnostics.Stopwatch.StartNew();
                var r = await venta(i);
                reloj.Stop();
                Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
                tiempos.Add(reloj.Elapsed.TotalMilliseconds);
            }

            tiempos.Sort();
            lineas.Add(FormattableString.Invariant($"{nombre}: mediana {tiempos[Muestras / 2]:F1} ms; p95 {tiempos[(Muestras * 95) / 100]:F1} ms; media {tiempos.Average():F1} ms"));
        }

        await MedirAsync("una caja, venta con piezas", i => VentaAsync(e, admin, ConPiezas, new { conceptoId = productos[0], almacenId = almacen }, "mp-" + i));
        await MedirAsync("una caja, venta de servicios", i => VentaAsync(e, admin, DeServicios, new { }, "ms-" + i));

        var total = System.Diagnostics.Stopwatch.StartNew();
        var respuestas = (await Task.WhenAll(Enumerable.Range(0, 12).Select(caja => Task.Run(async () =>
        {
            var propias = new List<RespuestaHttp>();
            for (var i = 0; i < 25; i++)
            {
                propias.Add(caja < 6
                    ? await VentaAsync(e, admin, ConPiezas, new { conceptoId = productos[caja], almacenId = almacen }, $"mc-{caja}-{i}")
                    : await VentaAsync(e, admin, DeServicios, new { }, $"mc-{caja}-{i}"));
            }

            return propias;
        })))).SelectMany(r => r).ToList();
        total.Stop();
        lineas.Add(FormattableString.Invariant(
            $"doce cajas a la vez, 300 ventas: {total.Elapsed.TotalMilliseconds:F0} ms; terminadas {respuestas.Count(r => r.Estado == HttpStatusCode.Created)}; rechazadas {respuestas.Count(r => r.Estado != HttpStatusCode.Created)}"));
        await File.WriteAllLinesAsync(archivo, lineas);
    }
}
