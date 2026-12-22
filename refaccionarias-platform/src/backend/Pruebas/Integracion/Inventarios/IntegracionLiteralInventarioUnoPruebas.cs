using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Inventarios.Aplicacion;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Compras;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// IT-778: las filas PI-INV-01 a PI-INV-03 de <c>pruebas-integracion.md</c> §2, recorridas de extremo a extremo por la API (SPEC-INV-001, SPEC-INV-002, SPEC-COM-001, SPEC-VEN-001).
/// Datos ficticios; rutas, códigos y tipos van escritos aquí con literales propios (L4).
/// </summary>
public sealed class IntegracionLiteralInventarioUnoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string[] PermisosDeComprador => [.. EscenarioVentas.Todos.Concat(EscenarioTerceros.Todos).Concat(MarcoDeCompras.PermisosDeCom).Distinct()];

    private static async Task<decimal> DisponibleAsync(EscenarioDeSesion e, string token, Guid concepto) =>
        await e.EnOperacionAsync(async s =>
        {
            var sesion = await s.GetRequiredService<ValidarSesion>().EjecutarAsync(token, CancellationToken.None);
            Assert.True(sesion.EsCorrecto, sesion.Error?.Mensaje);
            return await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct => Plataforma.Compartido.Resultado.Correcto(await s.GetRequiredService<IExistencias>().DisponibleVendibleAsync([concepto], ct)), CancellationToken.None);
        }) is { Valor: { } v } ? v[concepto] : throw new InvalidOperationException("Sin resultado.");

    private static async Task<(string Id, string Linea)> CompraAsync(EscenarioDeSesion e, string token, string proveedor, string almacen, string concepto, decimal cantidad, decimal costo, string documento)
    {
        var id = Guid.CreateVersion7();
        var linea = Guid.CreateVersion7();
        var r = await e.PublicarAsync(
            "/api/v1/com/compras", token,
            new { compraId = id, proveedorId = proveedor, documentoProveedor = documento, almacenId = almacen, lineas = new[] { new { lineaId = linea, conceptoId = concepto, cantidad, costoUnitario = costo } } });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return (id.ToString(), linea.ToString());
    }

    private static async Task RecibirAsync(EscenarioDeSesion e, string token, string compra, string linea, decimal cantidad)
    {
        var cuerpo = new { recepcionId = Guid.CreateVersion7(), lineas = new[] { new { recepcionLineaId = Guid.CreateVersion7(), compraLineaId = linea, cantidadRecibida = cantidad, cantidadDanada = 0m } } };
        var r = await e.ConClaveAsync(HttpMethod.Post, $"/api/v1/com/compras/{compra}/recepciones", token, cuerpo, Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_INV_01_dos_recepciones_de_4_y_6_a_distinto_costo_venden_3_al_promedio_vigente_y_no_queda_nada_pendiente()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "PI-INV-01", 100m);
        var comprador = await e.UsuarioConLimitesAsync("comprador", PermisosDeComprador);
        await e.SerieAsync(t.Admin, "com.compra");
        await e.SerieAsync(t.Admin, "com.recepcion");
        var proveedor = await e.TerceroOkAsync(comprador, "Proveedor Ficticio PI-INV-01", "ABC010101XX1", ["proveedor"]);

        // Hallazgo (ficha, §Entrada): una compra guarda un solo costo por línea y no se cambia tras recibir (SPEC-COM-001 §5.1, PUT solo sin recepciones), así que «a otro costo»
        // se recorre con dos compras: 4 piezas a A = 10.1111 y 6 piezas a B = 15.2222, cada una recibida completa.
        var (compraA, lineaA) = await CompraAsync(e, comprador, proveedor, t.Almacen, producto, 4m, 10.1111m, "FAC-PI-INV-01-A");
        await RecibirAsync(e, comprador, compraA, lineaA, 4m);
        Assert.Equal(10.1111m, await e.CostoAsync(producto));
        var (compraB, lineaB) = await CompraAsync(e, comprador, proveedor, t.Almacen, producto, 6m, 15.2222m, "FAC-PI-INV-01-B");
        await RecibirAsync(e, comprador, compraB, lineaB, 6m);

        // Verificación 1 (tabla de PI-INV-01, «costo promedio correcto»): (4 × 10.1111 + 6 × 15.2222) / 10 = 13.17776, a 4 decimales 13.1778.
        Assert.Equal(13.1778m, await e.CostoAsync(producto));
        Assert.Equal(10m, await e.ExistenciaAsync(producto, t.Almacen));

        // Venta de 3.
        var venta = EscenarioVentas.NuevoId();
        var r = await e.CalcularYVenderAsync(t.Admin, venta, [new LineaDePrueba(producto, 3m)]);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);

        // Verificación 2 («costo de la venta igual al promedio vigente»): la línea y el movimiento de salida llevan 13.1778 y el promedio no se mueve por vender.
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", "costo_unitario = 13.1778 AND cantidad = 3"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta' AND sentido = -1 AND cantidad = 3 AND costo_unitario = 13.1778"));
        Assert.Equal(13.1778m, await e.CostoAsync(producto));
        Assert.Equal(7m, await e.ExistenciaAsync(producto, t.Almacen));

        // Verificación 3 («pendiente de recibir en cero»).
        foreach (var (compra, cantidad) in new[] { (compraA, 4m), (compraB, 6m) })
        {
            var detalle = await e.ObtenerAsync($"/api/v1/com/compras/{compra}", comprador);
            Assert.True(detalle.Estado == HttpStatusCode.OK, detalle.Texto);
            var l = Assert.Single(detalle.Cuerpo.GetProperty("lineas").EnumerateArray());
            Assert.Equal((cantidad, 0m), (l.GetProperty("recibida").GetDecimal(), l.GetProperty("pendiente").GetDecimal()));
        }

        await e.AssertSaldosIgualesALosMovimientosAsync();
    }


    [Fact(Timeout = 300_000)]
    public async Task PI_INV_02_el_conteo_descuenta_la_venta_intermedia_y_su_ajuste_con_folio_compensa_sin_editar_los_movimientos_anteriores()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "PI-INV-02", 100m, existencia: 10m, costo: 4m);
        var supervisor = await e.UsuarioConLimiteAsync("supervisor-conteo", [PermisosDeInventarios.AjusteAutorizar, PermisosDeInventarios.ExistenciaConsultar], null);
        await e.SerieAsync(t.Admin, "inv.conteo");
        await e.SerieAsync(t.Admin, "inv.ajuste");

        // Conteo abierto con existencia E = 10; durante el conteo se confirma una venta de v = 2; se cuenta 7.
        var abre = await e.PublicarAsync("/api/v1/inv/conteos", t.Admin, new { almacenId = t.Almacen, tipo = "completo" });
        Assert.Equal(HttpStatusCode.Created, abre.Estado);
        var id = abre.Propiedad("id")!;
        var venta = await e.CalcularYVenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new LineaDePrueba(producto, 2m)]);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        Assert.Equal(8m, await e.ExistenciaAsync(producto, t.Almacen));
        var antes = await e.ConsultarEscalarAsync<string>("SELECT GROUP_CONCAT(CONCAT(HEX(id), ':', tipo, ':', sentido, ':', cantidad, ':', costo_unitario) ORDER BY secuencia SEPARATOR '|') FROM inv_movimiento");
        Assert.Equal(2, await e.ContarAsync("inv_movimiento"));

        var captura = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/capturar", t.Admin, new { lineas = new[] { new { conceptoId = producto, cantidad = 7 } }, version = 1 });
        Assert.Equal(HttpStatusCode.OK, captura.Estado);
        var cierre = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/cerrar", t.Admin, new { version = 2 });
        Assert.Equal(HttpStatusCode.OK, cierre.Estado);

        // Verificación 1 («diferencia calculada descontando la venta intermedia»): 7 − (10 − 2) = −1, no 7 − 10 = −3.
        var cerrado = await e.ObtenerAsync($"/api/v1/inv/conteos/{id}", supervisor);
        var linea = Assert.Single(cerrado.Cuerpo.GetProperty("lineas").EnumerateArray());
        Assert.Equal((10m, -2m, -1m), (linea.GetProperty("existenciaFoto").GetDecimal(), linea.GetProperty("movimientosDurante").GetDecimal(), linea.GetProperty("diferencia").GetDecimal()));

        // Verificación 2 («ajuste con folio»): lo autoriza otra persona, nace AJ-00001 y su movimiento es una salida de 1; los anteriores no cambian (BR-INV-001).
        var autoriza = await e.PublicarAsync($"/api/v1/inv/conteos/{id}/autorizar", supervisor, new { version = 3 });
        Assert.Equal(HttpStatusCode.OK, autoriza.Estado);
        Assert.Equal("AJ-00001", autoriza.Cuerpo.GetProperty("ajuste").GetProperty("folio").GetString());
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'ajuste_conteo' AND sentido = -1 AND cantidad = 1"));
        Assert.Equal(3, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(antes, await e.ConsultarEscalarAsync<string>("SELECT GROUP_CONCAT(CONCAT(HEX(id), ':', tipo, ':', sentido, ':', cantidad, ':', costo_unitario) ORDER BY secuencia SEPARATOR '|') FROM inv_movimiento WHERE tipo <> 'ajuste_conteo'"));
        Assert.Equal(7m, await e.ExistenciaAsync(producto, t.Almacen));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_INV_03_la_reserva_que_vence_devuelve_el_disponible_sin_mover_la_existencia_y_publica_el_evento_de_liberacion()
    {
        using var e = await EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?>(EscenarioInventarios.Ajustes) { ["Plataforma:Inventarios:TareasProgramadas"] = "false" });
        var admin = await e.AdminAsync();
        var almacen = await e.AlmacenAsync(admin);
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "PI-INV-03");
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 10m, 5m)).EsCorrecto);
        var concepto = Guid.Parse(producto);

        // Antes de reservar: disponible = E = 10.
        Assert.Equal(10m, await DisponibleAsync(e, admin, concepto));

        // Durante: reserva de 4 a una hora; disponible = 10 − 4 = 6 y la existencia sigue en 10 (BR-INV-004).
        var reserva = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ReservarAsync(
            EscenarioInventarios.Linea("ven.pedido_linea"), concepto, Guid.Parse(almacen), 4m, e.Reloj.Ahora.AddHours(1), false, CancellationToken.None));
        Assert.True(reserva.EsCorrecto, reserva.Error?.Mensaje);
        Assert.Equal(6m, await DisponibleAsync(e, admin, concepto));
        Assert.Equal(10m, await e.ExistenciaAsync(producto, almacen));
        var movimientos = await e.ContarAsync("inv_movimiento");

        // Vence: sin dormir, se adelanta el reloj y corre la tarea de INV.
        e.Reloj.Avanzar(TimeSpan.FromHours(2));
        Assert.Equal(1, await e.EnOperacionAsync(s => s.GetRequiredService<TareasDeInventarios>().LiberarReservasVencidasAsync(CancellationToken.None)));

        // Después: disponible vuelve a E = 10, la existencia no cambió, no hay movimiento nuevo y el evento de liberación salió una sola vez con su motivo.
        Assert.Equal(10m, await DisponibleAsync(e, admin, concepto));
        Assert.Equal(10m, await e.ExistenciaAsync(producto, almacen));
        Assert.Equal(0m, await e.ReservadoAsync(producto, almacen));
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(1, await e.ContarAsync("inv_reserva", "estado = 'liberada' AND liberada_motivo = 'vencida'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'inv.reserva.liberada' AND cuerpo LIKE '%vencida%'"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }
}
