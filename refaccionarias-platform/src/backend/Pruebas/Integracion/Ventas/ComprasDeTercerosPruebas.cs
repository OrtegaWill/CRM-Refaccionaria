using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// <c>IComprasDeTerceros</c> implementado por VEN (SPEC-CRM-002 §5 y §6.6, T-06; IT-431). Llamado sin sesión. Datos ficticios; fechas y totales escritos a mano (L4).
/// Compra = venta confirmada y no cancelada, por su fecha local; una devolución no la borra (BR-CORE-001, BR-CORE-002).
/// </summary>
public sealed class ComprasDeTercerosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly AlcanceDeCompras Propio = new(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);

    private static Task<T> ContratoAsync<T>(MundoDeCorrecciones m, Func<IComprasDeTerceros, Task<T>> trabajo) =>
        m.E.EnOperacionAsync(s => trabajo(s.GetRequiredService<IComprasDeTerceros>()));

    private static Task FechaAsync(MundoDeCorrecciones m, string documento, string fecha) =>
        m.E.EjecutarAsync($"UPDATE ven_documento SET fecha_local = '{fecha}', creado_en = '{fecha} 12:00:00' WHERE id = UUID_TO_BIN('{documento}')");

    private async Task<(MundoDeCorrecciones M, string Producto)> MundoAsync()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var p = await m.E.ProductoAsync(m.T, "CMP-1", 100m, existencia: 100m);
        return (m, p);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_CRM_002_la_ultima_compra_ignora_la_cancelada_y_no_la_borra_una_devolucion()
    {
        var (m, p) = await MundoAsync();
        using var escenario = m.E;
        var cliente = await m.E.ClienteAsync(m.T, "Cliente A");
        var vieja = await m.VenderAsync([new(p, 1m)], cliente);
        var devuelta = await m.VenderAsync([new(p, 2m)], cliente);
        var cancelada = await m.VenderAsync([new(p, 3m)], cliente);
        await FechaAsync(m, vieja, "2026-01-10");
        await FechaAsync(m, devuelta, "2026-02-10");
        await FechaAsync(m, cancelada, "2026-03-10");
        Assert.True((await m.CancelarAutorizadaAsync(cancelada)).Estado == System.Net.HttpStatusCode.OK);
        var linea = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{devuelta}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        Assert.True((await m.DevolverAutorizadaAsync(devuelta, [EscenarioCorrecciones.Linea(linea, 2m)])).Estado == System.Net.HttpStatusCode.Created);

        var r = await ContratoAsync(m, c => c.UltimasComprasAsync(Propio, [Guid.Parse(cliente), Guid.NewGuid()], CancellationToken.None));

        var ultima = Assert.Single(r).Value;
        Assert.Equal((Guid.Parse(devuelta), new DateOnly(2026, 2, 10), 200m), (ultima.DocumentoId, ultima.Fecha, ultima.Total));
        Assert.Empty(await ContratoAsync(m, c => c.UltimasComprasAsync(Propio, [], CancellationToken.None)));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_CRM_002_las_compras_en_el_periodo_incluyen_los_extremos_separan_monedas_y_excluyen_canceladas()
    {
        var (m, p) = await MundoAsync();
        using var escenario = m.E;
        var cliente = await m.E.ClienteAsync(m.T, "Cliente B");
        var antes = await m.VenderAsync([new(p, 1m)], cliente);
        var primero = await m.VenderAsync([new(p, 1m)], cliente);
        var ultimo = await m.VenderAsync([new(p, 2m)], cliente);
        var enDolares = await m.VenderAsync([new(p, 1m)], cliente);
        var cancelada = await m.VenderAsync([new(p, 1m)], cliente);
        var despues = await m.VenderAsync([new(p, 1m)], cliente);
        await FechaAsync(m, antes, "2026-04-09");
        await FechaAsync(m, primero, "2026-04-10");
        await FechaAsync(m, ultimo, "2026-04-30");
        await FechaAsync(m, enDolares, "2026-04-15");
        await FechaAsync(m, cancelada, "2026-04-20");
        await FechaAsync(m, despues, "2026-05-01");
        await m.E.EjecutarAsync($"UPDATE ven_documento SET moneda = 'USD' WHERE id = UUID_TO_BIN('{enDolares}')");
        Assert.True((await m.CancelarAutorizadaAsync(cancelada)).Estado == System.Net.HttpStatusCode.OK);

        var r = await ContratoAsync(m, c => c.ComprasEnPeriodoAsync(Propio, [Guid.Parse(cliente)], new DateOnly(2026, 4, 10), new DateOnly(2026, 4, 30), CancellationToken.None));

        var res = Assert.Single(r).Value;
        Assert.Equal(3, res.Compras);
        var monedas = res.Totales.ToDictionary(t => t.Moneda, t => t.Total);
        Assert.Equal(2, monedas.Count);
        Assert.Equal(100m, monedas["USD"]);
        Assert.Equal(300m, monedas.Single(x => x.Key != "USD").Value);
        Assert.Empty(await ContratoAsync(m, c => c.ComprasEnPeriodoAsync(Propio, [Guid.Parse(cliente)], new DateOnly(2026, 4, 30), new DateOnly(2026, 4, 10), CancellationToken.None)));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_CRM_002_sin_compra_en_n_dias_corte_exacto_sin_canceladas_y_paginacion_estable()
    {
        var (m, p) = await MundoAsync();
        using var escenario = m.E;
        var hoy = new DateOnly(2026, 6, 30);
        var clientes = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            clientes.Add(await m.E.ClienteAsync(m.T, $"Cliente S{i}"));
        }

        // 0 y 1 compraron el mismo día (empate: manda el identificador); 2 hace justo 30 días; 3 hace 29 (reciente); 4 compró hace 60 pero su compra reciente fue cancelada.
        var docs = new[] { await m.VenderAsync([new(p, 1m)], clientes[0]), await m.VenderAsync([new(p, 1m)], clientes[1]), await m.VenderAsync([new(p, 1m)], clientes[2]),
            await m.VenderAsync([new(p, 1m)], clientes[3]), await m.VenderAsync([new(p, 1m)], clientes[4]), await m.VenderAsync([new(p, 1m)], clientes[4]) };
        await FechaAsync(m, docs[0], "2026-04-01");
        await FechaAsync(m, docs[1], "2026-04-01");
        await FechaAsync(m, docs[2], "2026-05-31");
        await FechaAsync(m, docs[3], "2026-06-01");
        await FechaAsync(m, docs[4], "2026-05-01");
        await FechaAsync(m, docs[5], "2026-06-20");
        Assert.True((await m.CancelarAutorizadaAsync(docs[5])).Estado == System.Net.HttpStatusCode.OK);

        var todos = await ContratoAsync(m, c => c.SinCompraAsync(Propio, hoy, 30, 0, 50, CancellationToken.None));
        var conteo = await ContratoAsync(m, c => c.SinCompraAsync(Propio, hoy, 30, 0, 0, CancellationToken.None));
        var paginas = new List<Guid>();
        for (var saltar = 0; saltar < 4; saltar += 2)
        {
            paginas.AddRange((await ContratoAsync(m, c => c.SinCompraAsync(Propio, hoy, 30, saltar, 2, CancellationToken.None))).Elementos.Select(e => e.TerceroId));
        }

        Assert.Equal(4, todos.Total);
        Assert.Equal((4, 0), (conteo.Total, conteo.Elementos.Count));
        Assert.DoesNotContain(todos.Elementos, e => e.TerceroId == Guid.Parse(clientes[3]));
        Assert.Equal(paginas, todos.Elementos.Select(e => e.TerceroId).ToList());
        Assert.Equal(4, paginas.Distinct().Count());
        var empatados = new[] { Guid.Parse(clientes[0]), Guid.Parse(clientes[1]) }.Order().ToList();
        Assert.Equal(empatados, todos.Elementos.Take(2).Select(e => e.TerceroId).ToList());
        Assert.Equal(("Cliente S4", new DateOnly(2026, 5, 1)), (todos.Elementos[2].Nombre, todos.Elementos[2].UltimaCompra.Fecha));
        Assert.Equal(new DateOnly(2026, 5, 31), todos.Elementos[3].UltimaCompra.Fecha);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ContratoAsync(m, c => c.SinCompraAsync(Propio, hoy, 0, 0, 10, CancellationToken.None)));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_002_otra_sucursal_u_otra_empresa_no_ve_ni_cuenta_las_compras()
    {
        var (m, p) = await MundoAsync();
        using var escenario = m.E;
        var cliente = await m.E.ClienteAsync(m.T, "Cliente C");
        var propia = await m.VenderAsync([new(p, 1m)], cliente);
        var ajena = await m.VenderAsync([new(p, 5m)], cliente);
        await FechaAsync(m, propia, "2026-03-01");
        await FechaAsync(m, ajena, "2026-04-01");
        await m.E.EjecutarAsync($"UPDATE ven_documento SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{ajena}')");
        var ids = new[] { Guid.Parse(cliente) };
        var periodo = (new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        var ultima = await ContratoAsync(m, c => c.UltimasComprasAsync(Propio, ids, CancellationToken.None));
        var enPeriodo = await ContratoAsync(m, c => c.ComprasEnPeriodoAsync(Propio, ids, periodo.Item1, periodo.Item2, CancellationToken.None));
        var sin = await ContratoAsync(m, c => c.SinCompraAsync(Propio, new DateOnly(2026, 12, 31), 30, 0, 10, CancellationToken.None));

        Assert.Equal(Guid.Parse(propia), ultima[ids[0]].DocumentoId);
        Assert.Equal(1, enPeriodo[ids[0]].Compras);
        Assert.Equal(Guid.Parse(propia), Assert.Single(sin.Elementos).UltimaCompra.DocumentoId);
        foreach (var ajeno in new[] { new AlcanceDeCompras(EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId), new AlcanceDeCompras(EscenarioDeSesion.EmpresaId, Guid.NewGuid()) })
        {
            Assert.Empty(await ContratoAsync(m, c => c.UltimasComprasAsync(ajeno, ids, CancellationToken.None)));
            Assert.Empty(await ContratoAsync(m, c => c.ComprasEnPeriodoAsync(ajeno, ids, periodo.Item1, periodo.Item2, CancellationToken.None)));
            Assert.Equal(0, (await ContratoAsync(m, c => c.SinCompraAsync(ajeno, new DateOnly(2026, 12, 31), 30, 0, 10, CancellationToken.None))).Total);
        }
    }
}
