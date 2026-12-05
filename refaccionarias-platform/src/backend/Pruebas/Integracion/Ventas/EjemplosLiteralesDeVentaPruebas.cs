using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-235: los ejemplos de <c>criterios-aceptacion.md</c> con sus cifras literales, por HTTP (AC-VEN-01 reescrito para E1, AC-VEN-04 con tres líneas y AC-VEN-09). Los valores
/// esperados van escritos aquí (L4). Datos ficticios.
/// </summary>
public sealed class EjemplosLiteralesDeVentaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 240_000)]
    public async Task CP_VEN_01_AC_VEN_01_BR_VEN_004_cliente_8_manual_12_queda_el_manual_y_manual_5_queda_el_del_cliente_sin_sumarse()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "LIT-1", 100m, existencia: 10m);
        var cliente = await e.ClienteAsync(t, "Cliente Ficticio con 8 %", new { descuentoPorcentaje = 8m, version = 0 });
        var vendedor = await e.UsuarioConLimitesAsync("vendedor", EscenarioVentas.PermisosDeVender, new Dictionary<string, decimal> { ["ven.descuento.manual"] = 10m });

        // Manual de 12 %, sobre su límite de 10 %: pide autorización y la línea queda con un solo descuento, el manual (88.00; sumados serían 80.00).
        LineaDePrueba[] conDoce = [new(producto, 1m, DescuentoManual: 12m)];
        var documentoDeDoce = EscenarioVentas.NuevoId();
        await AssertLineaAsync(e, vendedor, conDoce, cliente, "manual", 12m, 12m, 88m);
        var pedida = await e.VenderAsync(vendedor, documentoDeDoce, conDoce, 88m, cliente);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        Assert.Equal("ven.descuento.autorizar", pedida.Propiedad("accion"));
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        await e.AprobarAsync(t, pedida.Propiedad("solicitudId")!);
        var conManual = await e.VenderAsync(vendedor, documentoDeDoce, conDoce, 88m, cliente, autorizacionId: pedida.Propiedad("solicitudId"));
        Assert.True(conManual.Estado == HttpStatusCode.Created, conManual.Texto);
        await AssertDocumentoAsync(e, vendedor, documentoDeDoce, "manual", 12m, 88m);

        // «En su lugar» manual de 5 %: gana el 8 % del cliente (92.00; sumados serían 87.00) y no pide autorización.
        LineaDePrueba[] conCinco = [new(producto, 1m, DescuentoManual: 5m)];
        var documentoDeCinco = EscenarioVentas.NuevoId();
        await AssertLineaAsync(e, vendedor, conCinco, cliente, "cliente", 8m, 8m, 92m);
        var conCliente = await e.VenderAsync(vendedor, documentoDeCinco, conCinco, 92m, cliente);
        Assert.True(conCliente.Estado == HttpStatusCode.Created, conCliente.Texto);
        await AssertDocumentoAsync(e, vendedor, documentoDeCinco, "cliente", 8m, 92m);
    }

    /// <summary>
    /// AC-VEN-04 con tres líneas. El servidor registra las salidas antes que el pago, así que la falla se inyecta en los dos puntos que rodean el ejemplo: antes de la última de
    /// las tres salidas (con las dos primeras ya insertadas) y después de registrar el pago.
    /// </summary>
    [Fact(Timeout = 300_000)]
    public async Task CP_VEN_04_AC_VEN_04_BR_VEN_008_venta_de_tres_lineas_que_falla_antes_de_la_ultima_salida_o_despues_del_pago_no_deja_venta_pago_ni_movimiento()
    {
        var fallas = new Fallas();
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto, fallas);
        var e = m.E;
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var segundo = await e.ProductoAsync(m.T, "TRES-2", 200m, existencia: 20m);
        var tercero = await e.ProductoAsync(m.T, "TRES-3", 300m, existencia: 30m);
        var documento = EscenarioVentas.NuevoId();
        LineaDePrueba[] lineas = [new(m.Producto, 1m), new(segundo, 2m), new(tercero, 3m)];
        var cuerpo = new { documentoId = documento, lineas = lineas.Select(l => l.Cuerpo).ToList(), totalEsperado = 1400m, aCredito = false, pagos = new[] { MarcoDeCobro.Pago("efectivo", 1400m) } };
        var movimientosAntes = await e.ContarAsync("inv_movimiento");
        var eventosAntes = await e.ContarAsync("syn_bandeja_salida");
        var bitacoraAntes = await e.ContarAsync("core_bitacora");
        Task<RespuestaHttp> VenderAsync(string clave) => e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/ventas", m.Cajero, cuerpo, clave);

        async Task NoQuedaNadaAsync(string paso)
        {
            Assert.True(await e.ContarAsync("ven_documento") == 0, paso);
            Assert.True(await e.ContarAsync("ven_documento_linea") == 0, paso);
            Assert.True(await e.ContarAsync("pos_pago") == 0, paso);
            Assert.True(await e.ContarAsync("inv_movimiento") == movimientosAntes, paso);
            Assert.True(await e.ExistenciaAsync(m.Producto, m.T.Almacen) == 50m, paso);
            Assert.True(await e.ExistenciaAsync(segundo, m.T.Almacen) == 20m, paso);
            Assert.True(await e.ExistenciaAsync(tercero, m.T.Almacen) == 30m, paso);
            Assert.True(await e.FolioSiguienteAsync() == 1L, paso);
            Assert.True(await e.ContarAsync("syn_bandeja_salida") == eventosAntes, paso);
            Assert.True(await e.ContarAsync("core_bitacora") == bitacoraAntes, paso);
        }

        // Con dos salidas de venta ya insertadas, la base rechaza la tercera. Si no se llegara a la tercera, la venta pasaría y la prueba fallaría.
        await e.EjecutarAsync(
            "CREATE TRIGGER prueba_falla_tercera_salida BEFORE INSERT ON inv_movimiento FOR EACH ROW BEGIN "
            + "IF NEW.tipo = 'salida_venta' AND (SELECT COUNT(*) FROM inv_movimiento WHERE tipo = 'salida_venta') = 2 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'falla en la tercera salida'; END IF; END");
        var antesDeLaUltima = await VenderAsync("tres-salida");
        Assert.True(antesDeLaUltima.Estado == HttpStatusCode.InternalServerError, antesDeLaUltima.Texto);
        await NoQuedaNadaAsync("antes de la última salida");
        await e.EjecutarAsync("DROP TRIGGER prueba_falla_tercera_salida");

        foreach (var paso in new[] { "pos.pago", "aplicar" })
        {
            fallas.Paso = paso;
            fallas.Limpiar();
            var despuesDelPago = await VenderAsync("tres-" + paso);
            Assert.True(despuesDelPago.Estado == HttpStatusCode.InternalServerError, paso + ": " + despuesDelPago.Texto);
            Assert.Contains(paso, fallas.Llamadas);
            Assert.Contains("inv", fallas.Llamadas);
            await NoQuedaNadaAsync(paso);
        }

        // Sin fallas, la misma venta deja las tres salidas y su pago.
        fallas.Paso = null;
        var confirmada = await VenderAsync("tres-final");
        Assert.True(confirmada.Estado == HttpStatusCode.Created, confirmada.Texto);
        Assert.Equal("S1V-000001", confirmada.Propiedad("folio"));
        Assert.Equal(3, await e.ContarAsync("ven_documento_linea"));
        Assert.Equal(3, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        Assert.Equal(1, await e.ContarAsync("pos_pago"));
        Assert.Equal((49m, 18m, 27m), (await e.ExistenciaAsync(m.Producto, m.T.Almacen), await e.ExistenciaAsync(segundo, m.T.Almacen), await e.ExistenciaAsync(tercero, m.T.Almacen)));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_VEN_09_AC_VEN_09_BR_VEN_013_de_4_vendidas_con_3_devueltas_devolver_2_se_rechaza_y_solo_queda_1()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        var producto = await e.ProductoAsync(m.T, "LIT-9", 100m, existencia: 10m);
        var cliente = await e.ClienteAsync(m.T, "Cliente Ficticio que Devuelve");
        var documento = await m.VenderAsync([new(producto, 4m)], cliente);
        await m.CobrarAsync(documento, 400m);
        var linea = (await e.ObtenerAsync($"/api/v1/ven/documentos/{documento}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var tres = await m.DevolverAutorizadaAsync(documento, [EscenarioCorrecciones.Linea(linea, 3m)]);
        Assert.True(tres.Estado == HttpStatusCode.Created, tres.Texto);
        var movimientos = await e.ContarAsync("inv_movimiento");

        var dos = await m.DevolverAsync(documento, await m.VersionAsync(documento), [EscenarioCorrecciones.Linea(linea, 2m)]);

        Assert.True(dos.Estado == HttpStatusCode.UnprocessableEntity, dos.Texto);
        Assert.Equal("BR-VEN-013", dos.Codigo);
        var detalle = dos.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal((linea, 4m, 3m, 1m), (
            detalle.GetProperty("lineaId").GetString(), detalle.GetProperty("vendida").GetDecimal(), detalle.GetProperty("devuelta").GetDecimal(), detalle.GetProperty("devolvible").GetDecimal()));
        Assert.Equal(1, await e.ContarAsync("ven_devolucion"));
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(9m, await e.ExistenciaAsync(producto, m.T.Almacen));
        Assert.Equal(300m, await m.SaldoFavorAsync(cliente));

        // La que queda sí se puede devolver.
        var una = await m.DevolverAutorizadaAsync(documento, [EscenarioCorrecciones.Linea(linea, 1m)]);
        Assert.True(una.Estado == HttpStatusCode.Created, una.Texto);
    }

    private static async Task AssertLineaAsync(EscenarioDeSesion e, string token, LineaDePrueba[] lineas, string cliente, string tipo, decimal porcentaje, decimal monto, decimal importe)
    {
        var calculo = await e.CalcularAsync(token, lineas, cliente);
        Assert.True(calculo.Estado == HttpStatusCode.OK, calculo.Texto);
        var linea = calculo.Cuerpo.GetProperty("lineas")[0];
        var descuento = linea.GetProperty("descuento");
        Assert.Equal((tipo, porcentaje, monto, importe), (
            descuento.GetProperty("tipo").GetString(), descuento.GetProperty("porcentaje").GetDecimal(), descuento.GetProperty("monto").GetDecimal(), linea.GetProperty("importe").GetDecimal()));
        Assert.Single(linea.GetProperty("descuentos").EnumerateArray(), d => d.GetProperty("aplicado").GetBoolean());
        Assert.Equal(importe, calculo.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal());
    }

    private static async Task AssertDocumentoAsync(EscenarioDeSesion e, string token, string documento, string tipo, decimal porcentaje, decimal total)
    {
        var detalle = await e.ObtenerAsync($"/api/v1/ven/documentos/{documento}", token);
        Assert.True(detalle.Estado == HttpStatusCode.OK, detalle.Texto);
        var descuento = detalle.Cuerpo.GetProperty("lineas")[0].GetProperty("descuento");
        Assert.Equal((tipo, porcentaje, total), (descuento.GetProperty("tipo").GetString(), descuento.GetProperty("porcentaje").GetDecimal(), detalle.Cuerpo.GetProperty("total").GetDecimal()));
    }
}
