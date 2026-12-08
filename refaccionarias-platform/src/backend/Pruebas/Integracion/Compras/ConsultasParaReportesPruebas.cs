using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Compras;

/// <summary>
/// IT-453 (CQ1), SPEC-REP-002 §5.1 y §6.2, CP-REP-55, CP-REP-56 y CP-REP-61, BR-CORE-001 y BR-CORE-002: <see cref="IConsultasCompras"/> da compras netas por proveedor, pendientes de recibir y documentos abiertos,
/// solo de la empresa y las sucursales del alcance. Los datos se siembran por SQL en las tablas de COM; los montos son ficticios (los literales son propios, L4).
/// </summary>
public sealed class ConsultasParaReportesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly DateTime Antes = new(2026, 2, 10, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Dentro = new(2026, 3, 10, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Hoy = new(2026, 3, 20);

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string F(DateTime f) => "'" + f.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + "'";

    private sealed record Datos(EscenarioDeSesion E, Guid P1, Guid P2, Guid Producto, Guid Almacen, Guid Usuario, Guid OrdenPendiente, Guid OrdenCancelada, Guid OrdenCerrada, Guid OrdenAjena);

    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;
    private int _folio;

    private string Folio() => "T" + (++_folio).ToString("D4", CultureInfo.InvariantCulture);

    private async Task<Guid> CompraAsync(EscenarioDeSesion e, Guid sucursal, Guid proveedor, Guid? orden, Guid producto, decimal cantidad, Guid? linea = null)
    {
        var id = Guid.CreateVersion7();
        var folio = Folio();
        await e.EjecutarAsync($"INSERT INTO com_compra (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, documento_proveedor, orden_id, importe_total, huella, creado_en) VALUES ({B(id)}, {B(Empresa)}, {B(sucursal)}, 'T', {_folio}, '{folio}', {B(proveedor)}, 'D{folio}', {(orden is { } o ? B(o) : "NULL")}, 0, REPEAT('a', 64), {F(Antes)})");
        await e.EjecutarAsync($"INSERT INTO com_compra_linea (id, empresa_id, sucursal_id, compra_id, orden, concepto_id, cantidad, costo_unitario, importe, creado_en) VALUES ({B(linea ?? Guid.CreateVersion7())}, {B(Empresa)}, {B(sucursal)}, {B(id)}, 1, {B(producto)}, {cantidad.ToString(CultureInfo.InvariantCulture)}, 5, 0, {F(Antes)})");
        return id;
    }

    private static async Task<Guid> LineaDeCompraAsync(EscenarioDeSesion e, Guid compra) => Guid.Parse(await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM com_compra_linea WHERE compra_id = {B(compra)}"));

    private async Task<(Guid Recepcion, Guid Linea)> RecepcionAsync(Datos d, Guid sucursal, Guid compra, decimal cantidad, decimal costo, DateTime cuando, string tipo = "recepcion", Guid? corrige = null)
    {
        var id = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var folio = Folio();
        await d.E.EjecutarAsync($"INSERT INTO com_recepcion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, compra_id, tipo, corrige_a_id, almacen_id, huella, creado_en, creado_por) VALUES ({B(id)}, {B(Empresa)}, {B(sucursal)}, 'T', {_folio}, '{folio}', {B(compra)}, '{tipo}', {(corrige is { } c ? B(c) : "NULL")}, {B(d.Almacen)}, REPEAT('b', 64), {F(cuando)}, {B(d.Usuario)})");
        await d.E.EjecutarAsync($"INSERT INTO com_recepcion_linea (id, empresa_id, sucursal_id, recepcion_id, compra_linea_id, cantidad_recibida, costo_unitario, creado_en) VALUES ({B(linea)}, {B(Empresa)}, {B(sucursal)}, {B(id)}, {B(await LineaDeCompraAsync(d.E, compra))}, {cantidad.ToString(CultureInfo.InvariantCulture)}, {costo.ToString(CultureInfo.InvariantCulture)}, {F(cuando)})");
        return (id, linea);
    }

    private async Task DevolucionAsync(Datos d, Guid sucursal, Guid recepcion, Guid recepcionLinea, decimal cantidad, decimal costo, DateTime cuando)
    {
        var id = Guid.CreateVersion7();
        var folio = Folio();
        await d.E.EjecutarAsync($"INSERT INTO com_devolucion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, recepcion_id, motivo_id, huella, creado_en, creado_por) VALUES ({B(id)}, {B(Empresa)}, {B(sucursal)}, 'T', {_folio}, '{folio}', {B(recepcion)}, {B(Guid.CreateVersion7())}, REPEAT('c', 64), {F(cuando)}, {B(d.Usuario)})");
        await d.E.EjecutarAsync($"INSERT INTO com_devolucion_linea (id, empresa_id, sucursal_id, devolucion_id, recepcion_linea_id, origen, cantidad, almacen_id, movimiento_id, costo_unitario, costo_recepcion, creado_en) VALUES ({B(Guid.CreateVersion7())}, {B(Empresa)}, {B(sucursal)}, {B(id)}, {B(recepcionLinea)}, 'vendible', {cantidad.ToString(CultureInfo.InvariantCulture)}, {B(d.Almacen)}, {B(Guid.CreateVersion7())}, {costo.ToString(CultureInfo.InvariantCulture)}, {costo.ToString(CultureInfo.InvariantCulture)}, {F(cuando)})");
    }

    private async Task<Guid> OrdenAsync(Datos d, Guid sucursal, Guid proveedor, string estado, decimal cantidad, DateOnly? esperada, Guid? linea = null)
    {
        var id = Guid.CreateVersion7();
        var folio = Folio();
        await d.E.EjecutarAsync($"INSERT INTO com_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, proveedor_id, almacen_id, fecha_entrega_esperada, importe_total, estado, huella, creado_en) VALUES ({B(id)}, {B(Empresa)}, {B(sucursal)}, 'T', {_folio}, '{folio}', {B(proveedor)}, {B(d.Almacen)}, {(esperada is { } f ? "'" + f.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "'" : "NULL")}, {(cantidad * 5).ToString(CultureInfo.InvariantCulture)}, '{estado}', REPEAT('d', 64), {F(Antes)})");
        await d.E.EjecutarAsync($"INSERT INTO com_orden_linea (id, empresa_id, sucursal_id, orden_id, orden, concepto_id, cantidad, costo_unitario, importe, creado_en) VALUES ({B(linea ?? Guid.CreateVersion7())}, {B(Empresa)}, {B(sucursal)}, {B(id)}, 1, {B(d.Producto)}, {cantidad.ToString(CultureInfo.InvariantCulture)}, 5, {(cantidad * 5).ToString(CultureInfo.InvariantCulture)}, {F(Antes)})");
        return id;
    }

    private MarcoDeCompras? _marco;

    private async Task<Datos> SembrarAsync()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        _marco = m;
        var e = m.E;
        var p2 = await e.TerceroOkAsync(m.Admin, "Proveedor Ficticio Dos", "DEF010101XX2", ["proveedor"]);
        var usuario = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario LIMIT 1"));
        var d = new Datos(e, Guid.Parse(m.Proveedor), Guid.Parse(p2), Guid.Parse(m.Producto), Guid.Parse(m.Almacen), usuario, Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty);

        // Proveedor 1, sucursal 1: orden enviada de 10, con su compra; recibe 6 a 5.00, corrige -1, devuelve 2; otra recepción de 100 fuera del periodo.
        var orden = await OrdenAsync(d, S1, d.P1, "enviada", 10m, Hoy.AddDays(-3));
        var compra = await CompraAsync(e, S1, d.P1, orden, d.Producto, 10m);
        var (r1, l1) = await RecepcionAsync(d, S1, compra, 6m, 5m, Dentro);
        _ = await RecepcionAsync(d, S1, compra, -1m, 5m, Dentro, "correccion", r1);
        await DevolucionAsync(d, S1, r1, l1, 2m, 5m, Dentro);
        var compraVieja = await CompraAsync(e, S1, d.P1, null, d.Producto, 100m);
        _ = await RecepcionAsync(d, S1, compraVieja, 100m, 5m, Antes);

        // Cancelada y cerrada con el mismo faltante: no cuentan como pendientes.
        var cancelada = await OrdenAsync(d, S1, d.P1, "cancelada", 4m, Hoy.AddDays(-9));
        var cerrada = await OrdenAsync(d, S1, d.P1, "cerrada", 4m, Hoy.AddDays(-9));

        // Proveedor 2 en la otra sucursal: no debe entrar con el alcance de la sucursal 1.
        var ajena = await OrdenAsync(d, S2, d.P2, "enviada", 8m, Hoy.AddDays(-1));
        var compraAjena = await CompraAsync(e, S2, d.P2, null, d.Producto, 7m);
        _ = await RecepcionAsync(d, S2, compraAjena, 7m, 9m, Dentro);
        return d with { OrdenPendiente = orden, OrdenCancelada = cancelada, OrdenCerrada = cerrada, OrdenAjena = ajena };
    }

    private static AlcanceDeReporte Alcance(bool conCosto, params Guid[] sucursales) => new(Empresa, sucursales, null, conCosto);

    private static PeriodoDeReporte Periodo()
    {
        var ini = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
        var fin = new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero);
        return new PeriodoDeReporte(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), "UTC", [new DiaDelPeriodo(new DateOnly(2026, 3, 1), ini, fin)]);
    }

    private static Task<T> En<T>(EscenarioDeSesion e, Func<IConsultasCompras, Task<T>> f) => e.EnOperacionAsync(s => f(s.GetRequiredService<IConsultasCompras>()));

    [Fact(Timeout = 240_000)]
    public async Task CP_REP_55_las_compras_son_las_recepciones_con_correcciones_menos_las_devoluciones_del_periodo_y_solo_de_la_sucursal_del_alcance()
    {
        var d = await SembrarAsync();
        using var marco = d.E;
        var filas = await En(d.E, c => c.ComprasPorProveedorAsync(Alcance(true, S1), new FiltroDeComprasParaReporte(), Periodo(), CancellationToken.None));
        var fila = Assert.Single(filas);
        Assert.Equal(d.P1, fila.ProveedorId);
        Assert.Equal(S1, fila.SucursalId);
        Assert.Equal(5m, fila.CantidadRecibida);
        Assert.Equal(2m, fila.CantidadDevuelta);
        Assert.Equal(25m, fila.ImporteRecibido);
        Assert.Equal(10m, fila.ImporteDevuelto);
        Assert.Equal(15m, fila.Importe);

        var dos = await En(d.E, c => c.ComprasPorProveedorAsync(Alcance(true, S1, S2), new FiltroDeComprasParaReporte(), Periodo(), CancellationToken.None));
        Assert.Equal(2, dos.Count);
        Assert.Equal(63m, dos.Single(x => x.ProveedorId == d.P2).Importe);
        Assert.Empty(await En(d.E, c => c.ComprasPorProveedorAsync(Alcance(true, S1), new FiltroDeComprasParaReporte(ProveedorId: d.P2), Periodo(), CancellationToken.None)));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_REP_61_sin_costo_en_el_alcance_ningun_importe_sale_pero_las_cantidades_si()
    {
        var d = await SembrarAsync();
        using var marco = d.E;
        var fila = Assert.Single(await En(d.E, c => c.ComprasPorProveedorAsync(Alcance(false, S1), new FiltroDeComprasParaReporte(), Periodo(), CancellationToken.None)));
        Assert.Equal(5m, fila.CantidadRecibida);
        Assert.Null(fila.ImporteRecibido);
        Assert.Null(fila.ImporteDevuelto);
        Assert.Null(fila.Importe);
        var abiertas = await En(d.E, c => c.OrdenesAbiertasAsync(Alcance(false, S1), new DateTimeOffset(2026, 3, 20, 0, 0, 0, TimeSpan.Zero), CancellationToken.None));
        Assert.All(abiertas, a => Assert.Null(a.Importe));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_REP_56_los_pendientes_son_ordenado_menos_recibido_de_ordenes_enviadas_con_dias_de_atraso_y_sin_canceladas_ni_cerradas()
    {
        var d = await SembrarAsync();
        using var marco = d.E;
        var filas = await En(d.E, c => c.PendientesDeRecibirAsync(Alcance(true, S1), new FiltroDeComprasParaReporte(), Hoy, CancellationToken.None));
        var fila = Assert.Single(filas);
        Assert.Equal(d.OrdenPendiente, fila.OrdenId);
        Assert.Equal(10m, fila.Ordenada);
        Assert.Equal(5m, fila.Recibida);
        Assert.Equal(5m, fila.Pendiente);
        Assert.Equal(3, fila.DiasDeAtraso);
        Assert.DoesNotContain(filas, f => f.OrdenId == d.OrdenCancelada || f.OrdenId == d.OrdenCerrada || f.OrdenId == d.OrdenAjena);

        var adelantada = await En(d.E, c => c.PendientesDeRecibirAsync(Alcance(true, S1), new FiltroDeComprasParaReporte(), Hoy.AddDays(-10), CancellationToken.None));
        Assert.Equal(0, Assert.Single(adelantada).DiasDeAtraso);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_002_las_pendientes_y_abiertas_de_otra_sucursal_solo_salen_si_el_alcance_la_incluye()
    {
        var d = await SembrarAsync();
        using var marco = d.E;
        var ambas = await En(d.E, c => c.PendientesDeRecibirAsync(Alcance(true, S1, S2), new FiltroDeComprasParaReporte(), Hoy, CancellationToken.None));
        Assert.Contains(ambas, f => f.OrdenId == d.OrdenAjena && f.SucursalId == S2);
        var soloDos = await En(d.E, c => c.OrdenesAbiertasAsync(Alcance(true, S2), new DateTimeOffset(2026, 3, 20, 0, 0, 0, TimeSpan.Zero), CancellationToken.None));
        Assert.Equal(d.OrdenAjena, Assert.Single(soloDos).Id);
        Assert.Empty(await En(d.E, c => c.PendientesDeRecibirAsync(new AlcanceDeReporte(Guid.NewGuid(), [S1], null, true), new FiltroDeComprasParaReporte(), Hoy, CancellationToken.None)));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_REP_56_las_abiertas_son_requisiciones_registrada_o_en_atencion_y_ordenes_borrador_autorizada_o_enviada()
    {
        var d = await SembrarAsync();
        using var marco = d.E;
        var borrador = await OrdenAsync(d, S1, d.P1, "borrador", 2m, null);
        var autorizada = await OrdenAsync(d, S1, d.P1, "autorizada", 3m, null);

        async Task<(Guid Id, Guid Linea)> Requisicion(string? accion, decimal cantidad)
        {
            var id = Guid.CreateVersion7();
            var linea = Guid.CreateVersion7();
            var folio = Folio();
            await d.E.EjecutarAsync($"INSERT INTO com_requisicion (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado_accion, huella, creado_en) VALUES ({B(id)}, {B(Empresa)}, {B(S1)}, 'T', {_folio}, '{folio}', {(accion is null ? "NULL" : "'" + accion + "'")}, REPEAT('e', 64), {F(Antes)})");
            await d.E.EjecutarAsync($"INSERT INTO com_requisicion_linea (id, empresa_id, sucursal_id, requisicion_id, orden, concepto_id, cantidad, creado_en) VALUES ({B(linea)}, {B(Empresa)}, {B(S1)}, {B(id)}, 1, {B(d.Producto)}, {cantidad.ToString(CultureInfo.InvariantCulture)}, {F(Antes)})");
            return (id, linea);
        }

        var registrada = await Requisicion(null, 10m);
        var enAtencion = await Requisicion(null, 10m);
        var atendida = await Requisicion(null, 4m);
        var cancelada = await Requisicion("cancelada", 4m);
        var rechazada = await Requisicion("rechazada", 4m);
        var o1 = await OrdenAsync(d, S1, d.P1, "borrador", 4m, null);
        var o2 = await OrdenAsync(d, S1, d.P1, "cancelada", 4m, null);
        await d.E.EjecutarAsync($"UPDATE com_orden_linea SET requisicion_linea_id = {B(enAtencion.Linea)}, cantidad = 4 WHERE orden_id = {B(o1)}");
        await d.E.EjecutarAsync($"UPDATE com_orden_linea SET requisicion_linea_id = {B(registrada.Linea)}, cantidad = 4 WHERE orden_id = {B(o2)}");
        var o3 = await OrdenAsync(d, S1, d.P1, "cerrada", 4m, null);
        await d.E.EjecutarAsync($"UPDATE com_orden_linea SET requisicion_linea_id = {B(atendida.Linea)}, cantidad = 4 WHERE orden_id = {B(o3)}");

        var ahora = new DateTimeOffset(2026, 3, 20, 12, 0, 0, TimeSpan.Zero);
        var filas = await En(d.E, c => c.OrdenesAbiertasAsync(Alcance(true, S1), ahora, CancellationToken.None));
        var requisiciones = filas.Where(f => f.Tipo == "requisicion").ToList();
        Assert.Equal("registrada", requisiciones.Single(f => f.Id == registrada.Id).Estado);
        Assert.Equal("enAtencion", requisiciones.Single(f => f.Id == enAtencion.Id).Estado);
        Assert.DoesNotContain(requisiciones, f => f.Id == atendida.Id || f.Id == cancelada.Id || f.Id == rechazada.Id);
        Assert.Equal(2, requisiciones.Count);
        var ordenes = filas.Where(f => f.Tipo == "orden").Select(f => f.Id).ToHashSet();
        Assert.Contains(borrador, ordenes);
        Assert.Contains(autorizada, ordenes);
        Assert.Contains(d.OrdenPendiente, ordenes);
        Assert.DoesNotContain(d.OrdenCancelada, ordenes);
        Assert.DoesNotContain(d.OrdenCerrada, ordenes);
        Assert.DoesNotContain(d.OrdenAjena, ordenes);
        Assert.All(filas, f => Assert.Equal(38, f.AntiguedadEnDias));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_REP_55_el_resultado_sale_en_orden_total_por_sucursal_proveedor_concepto_y_almacen()
    {
        var d = await SembrarAsync();
        using var marco = d.E;
        var m = _marco!;
        var segundo = Guid.Parse(await d.E.ProductoAsync(m.Admin, await d.E.UnidadAsync(m.Admin, "PZB"), "COM-2"));
        // Cada proveedor recibe cada concepto en cada sucursal: 2 x 2 x 2 = 8 filas (las 2 del escenario base ya existen y se suman a su misma clave).
        foreach (var sucursal in new[] { S2, S1 })
        {
            foreach (var proveedor in new[] { d.P2, d.P1 })
            {
                foreach (var concepto in new[] { segundo, d.Producto })
                {
                    var compra = await CompraAsync(d.E, sucursal, proveedor, null, concepto, 3m);
                    _ = await RecepcionAsync(d, sucursal, compra, 3m, 2m, Dentro);
                }
            }
        }

        var filas = await En(d.E, c => c.ComprasPorProveedorAsync(Alcance(true, S2, S1), new FiltroDeComprasParaReporte(), Periodo(), CancellationToken.None));
        Assert.Equal(8, filas.Count);
        Assert.All(filas.Take(4), f => Assert.Equal(S1, f.SucursalId));
        Assert.All(filas.Skip(4), f => Assert.Equal(S2, f.SucursalId));
        var esperado = filas.OrderBy(f => f.SucursalId.ToString(), StringComparer.Ordinal).ThenBy(f => f.ProveedorId.ToString(), StringComparer.Ordinal).ThenBy(f => f.ConceptoId.ToString(), StringComparer.Ordinal).ToList();
        Assert.Equal(esperado.Select(f => (f.SucursalId, f.ProveedorId, f.ConceptoId)), filas.Select(f => (f.SucursalId, f.ProveedorId, f.ConceptoId)));
        var otra = await En(d.E, c => c.ComprasPorProveedorAsync(Alcance(true, S1, S2), new FiltroDeComprasParaReporte(), Periodo(), CancellationToken.None));
        Assert.Equal(filas.Select(f => (f.SucursalId, f.ProveedorId, f.ConceptoId)), otra.Select(f => (f.SucursalId, f.ProveedorId, f.ConceptoId)));
    }
}
