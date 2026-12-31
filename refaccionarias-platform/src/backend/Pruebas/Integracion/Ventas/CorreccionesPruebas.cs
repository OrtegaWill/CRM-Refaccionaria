using System.Net;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-050 parte 1, criterios 1, 3, 4, 5, 7, 8 y 9 sobre <c>POST /ven/documentos/{id}/cancelar</c> y <c>/ven/devoluciones</c> (SPEC-VEN-003 §5.1). La caja es de la parte 2: aquí no hay dinero que devolver.
/// Los costos de prueba (47.31 y 73.17) son inconfundibles dentro de un JSON. Datos ficticios.
/// </summary>
public sealed class CorreccionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string CostoDeLaSalida = "47.31";

    private static decimal Dec(RespuestaHttp r, string propiedad) => r.Cuerpo.GetProperty(propiedad).GetDecimal();

    private Task<MundoDeCorrecciones> MundoAsync(Fallas? fallas = null) => EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto, fallas);

    [Fact(Timeout = 240_000)]
    public async Task CP_VEN_08_Criterios_1_y_5_cancelar_regresa_la_pieza_al_almacen_y_al_costo_de_la_salida_sin_borrar_nada_y_repetirla_no_duplica()
    {
        using var m0 = Mundo(await MundoAsync());
        var m = m0.M;
        var p = await m.E.ProductoAsync(m.T, "CAN-1", 100m, existencia: 10m, costo: 47.31m);
        var doc = await m.VenderAsync([new(p, 2m)]);
        Assert.True((await m.E.EntradaAsync(m.T.Admin, p, m.T.Almacen, 10m, 73.17m)).EsCorrecto); // el promedio ya no es el de la salida
        var folio = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Propiedad("folio");

        var cancelacionId = EscenarioVentas.NuevoId();
        var r = await m.CancelarAutorizadaAsync(doc, cancelacionId: cancelacionId);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(("cancelado", cancelacionId, folio), (r.Propiedad("estado"), r.Propiedad("cancelacionId"), r.Propiedad("folio")));
        Assert.Equal((200m, 0m, 0m), (Dec(r, "importeCancelado"), Dec(r, "reembolsado"), Dec(r, "saldoFavorGenerado")));
        EscenarioCorrecciones.AssertSinCosto(r, CostoDeLaSalida, "73.17");

        // Criterio 5: vuelve al mismo almacén y con el costo con que salió (47.31), no con el promedio de hoy; el movimiento original sigue ahí (criterio 1).
        Assert.Equal(20m, await m.E.ExistenciaAsync(p, m.T.Almacen));
        Assert.Equal(1, await m.E.ContarAsync("inv_movimiento", "tipo = 'entrada_devolucion_cliente' AND costo_unitario = 47.31 AND compensa_a_id IS NOT NULL"));
        Assert.Equal(1, await m.E.ContarAsync("inv_movimiento", "tipo = 'salida_venta' AND costo_unitario = 47.31"));
        Assert.Equal(1, await m.E.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{doc}') AND estado = 'cancelado' AND saldo_por_pagar = 0 AND version = 2"));
        Assert.Equal(1, await m.E.ContarAsync("ven_documento_linea", $"documento_id = UUID_TO_BIN('{doc}')"));
        Assert.Equal(1, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.cancelado'"));

        var detalle = await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero);
        Assert.True(detalle.Cuerpo.TryGetProperty("cancelacion", out _), detalle.Texto);
        Assert.Equal(("cancelado", cancelacionId, "Motivo CANCEL"), (detalle.Propiedad("estado"), detalle.Cuerpo.GetProperty("cancelacion").GetProperty("id").GetString(), detalle.Cuerpo.GetProperty("cancelacion").GetProperty("motivo").GetString()));
        Assert.Equal((0m, false), (detalle.Cuerpo.GetProperty("devuelto").GetProperty("importe").GetDecimal(), detalle.Cuerpo.GetProperty("devuelto").GetProperty("total").GetBoolean()));

        // Repetir el mismo cancelacionId devuelve lo guardado sin tocar inventario; otro, 422 ven.documento.cancelado.
        var otraVez = await m.CancelarAsync(doc, 1, cancelacionId);
        Assert.True(otraVez.Estado == HttpStatusCode.OK, otraVez.Texto);
        Assert.Equal(cancelacionId, otraVez.Propiedad("cancelacionId"));
        Assert.Equal(1, await m.E.ContarAsync("inv_movimiento", "tipo = 'entrada_devolucion_cliente'"));
        var otra = await m.CancelarAsync(doc, 2, EscenarioVentas.NuevoId());
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.documento.cancelado"), (otra.Estado, otra.Codigo));
        await EscenarioInventarios.AssertSaldosIgualesALosMovimientosAsync(m.E);
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_VEN_08_Criterio_7_cancelar_exige_motivo_del_tipo_version_plazo_autorizacion_de_una_vez_ligada_al_documento_y_sin_dinero_en_caja()
    {
        using var m0 = Mundo(await MundoAsync());
        var m = m0.M;
        var p = await m.E.ProductoAsync(m.T, "CAN-2", 100m, existencia: 20m);
        var doc = await m.VenderAsync([new(p, 1m)]);
        var otro = await m.VenderAsync([new(p, 1m)]);

        Assert.Equal("ven.cancelacion.motivo_requerido", (await m.CancelarAsync(doc, 1, motivo: m.MotivoDevolver)).Codigo); // un motivo de otro tipo no vale
        Assert.Equal("ven.cancelacion.motivo_requerido", (await m.CancelarAsync(doc, 1, motivo: EscenarioVentas.NuevoId())).Codigo);
        Assert.Equal("core.version_obsoleta", (await m.CancelarAsync(doc, 7)).Codigo);

        var pedida = await m.CancelarAsync(doc, 1);
        Assert.Equal((HttpStatusCode.PreconditionRequired, "ven.cancelacion.autorizar", 100m), (pedida.Estado, pedida.Propiedad("accion"), Dec(pedida, "valorSolicitado")));
        var autorizacion = await m.AprobarSolicitudAsync(pedida);

        // La autorización es de ese documento y de ese importe: no sirve en otro, aunque valga lo mismo.
        var ajena = await m.CancelarAsync(otro, 1, autorizacion: autorizacion);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.autorizacion.no_valida"), (ajena.Estado, ajena.Codigo));
        Assert.Equal(1, await m.E.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{autorizacion}') AND estado = 'aprobada'")); // fallar no la gastó

        Assert.Equal(HttpStatusCode.OK, (await m.CancelarAsync(doc, 1, autorizacion: autorizacion)).Estado);
        Assert.Equal(0, await m.E.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{autorizacion}') AND estado = 'aprobada'")); // se consumió: solo una vez
        Assert.Equal(1, await m.E.ContarAsync("core_bitacora", $"entidad = 'ven_documento' AND accion = 'cancelar' AND autorizacion_id = UUID_TO_BIN('{autorizacion}')"));

        // Fuera de plazo (sin parámetro, solo el mismo día) y con un parámetro que lo amplía.
        await m.E.EjecutarAsync($"UPDATE ven_documento SET fecha_local = DATE_SUB(fecha_local, INTERVAL 3 DAY) WHERE id = UUID_TO_BIN('{otro}')");
        Assert.Equal("ven.cancelacion.fuera_de_plazo", (await m.CancelarAsync(otro, 1)).Codigo);
        await m.E.ParametroAsync(m.T.Admin, "ven.cancelacion_dias", "sucursal", "5");
        Assert.Equal(HttpStatusCode.OK, (await m.CancelarAutorizadaAsync(otro)).Estado);

        // Con dinero cobrado en caja no se cancela por aquí: es el reembolso de la caja.
        var cobrada = await m.VenderAsync([new(p, 1m)]);
        await m.CobrarAsync(cobrada, 100m);
        var caja = await m.CancelarAsync(cobrada, await m.VersionAsync(cobrada));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.operacion.requiere_caja", 100m), (caja.Estado, caja.Codigo, Dec(caja, "importeAReembolsar")));

        // Con devoluciones previas no se cancela: lo que falta se devuelve.
        var parcial = await m.VenderAsync([new(p, 1m), new(p, 1m)]);
        var lineas = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{parcial}", m.Cajero)).Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!).ToArray();
        Assert.Equal(HttpStatusCode.Created, (await m.DevolverAutorizadaAsync(parcial, [EscenarioCorrecciones.Linea(lineas[0], 1m)], "reembolso")).Estado);
        Assert.Equal("ven.cancelacion.con_devoluciones", (await m.CancelarAsync(parcial, await m.VersionAsync(parcial))).Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_VEN_09_Criterio_3_tres_devoluciones_parciales_de_un_importe_no_divisible_cierran_al_centavo_con_su_saldo_a_favor()
    {
        using var m0 = Mundo(await MundoAsync());
        var m = m0.M;
        var p = await m.E.ProductoAsync(m.T, "PAR-1", 3.33m, existencia: 10m, costo: 47.31m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente de devoluciones");
        var doc = await m.VenderAsync([new(p, 3m)], cliente);
        var total = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("total").GetDecimal();
        await m.CobrarAsync(doc, total);
        var linea = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;

        // Las tres partes suman el total al centavo (el cierre de base e impuestos de lo no divisible lo cubre CalculoDeDevolucionPruebas).
        var devueltos = new List<decimal>();
        for (var i = 0; i < 3; i++)
        {
            var calculo = await m.CalcularDevolucionAsync(doc, [EscenarioCorrecciones.Linea(linea, 1m)], "saldoFavor");
            Assert.True(calculo.Estado == HttpStatusCode.OK, calculo.Texto);
            Assert.Equal(3m - i, calculo.Cuerpo.GetProperty("lineas")[0].GetProperty("devolvible").GetDecimal());
            var r = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(linea, 1m)]);
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
            Assert.Equal((Dec(calculo, "importeDevolucion"), "registrada", i == 2), (Dec(r, "importeDevolucion"), r.Propiedad("estado"), r.Cuerpo.GetProperty("devueltoTotal").GetBoolean()));
            Assert.Equal(Dec(r, "importeDevolucion"), r.Cuerpo.GetProperty("saldoFavor").GetProperty("importe").GetDecimal());
            devueltos.Add(Dec(r, "importeDevolucion"));
            EscenarioCorrecciones.AssertSinCosto(r, CostoDeLaSalida);
        }

        Assert.Equal(total, devueltos.Sum());
        Assert.Equal(devueltos[0], devueltos[1]);
        Assert.True(Math.Abs(devueltos[2] - devueltos[1]) <= 0.02m);

        // El total devuelto es el total de la venta, al centavo; el saldo a favor, lo pagado.
        Assert.Equal(1, await m.E.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{doc}') AND importe_devuelto = total AND estado = 'confirmado'"));
        Assert.Equal(total, await m.SaldoFavorAsync(cliente));
        Assert.Equal(0L, await m.E.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM ven_devolucion_linea WHERE documento_id = UUID_TO_BIN('{doc}') AND base + (SELECT COALESCE(SUM(monto), 0) FROM ven_devolucion_linea_impuesto i WHERE i.devolucion_linea_id = ven_devolucion_linea.id) <> importe"));
        Assert.Equal(3, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'ven.devolucion.registrada'"));

        // Criterio 2 en secuencia: ya no queda nada que devolver (BR-VEN-013 con la línea).
        var exceso = await m.DevolverAsync(doc, await m.VersionAsync(doc), [EscenarioCorrecciones.Linea(linea, 1m)]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-VEN-013"), (exceso.Estado, exceso.Codigo));
        var detalle = exceso.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal((linea, 3m, 3m, 0m), (detalle.GetProperty("lineaId").GetString(), detalle.GetProperty("vendida").GetDecimal(), detalle.GetProperty("devuelta").GetDecimal(), detalle.GetProperty("devolvible").GetDecimal()));
        var detalleDoc = await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero);
        Assert.Equal((total, true), (detalleDoc.Cuerpo.GetProperty("devuelto").GetProperty("importe").GetDecimal(), detalleDoc.Cuerpo.GetProperty("devuelto").GetProperty("total").GetBoolean()));
        await EscenarioInventarios.AssertSaldosIgualesALosMovimientosAsync(m.E);
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_4_lo_que_aun_se_debe_nunca_va_a_saldo_a_favor_y_solo_lo_pagado_si()
    {
        using var m0 = Mundo(await MundoAsync());
        var m = m0.M;
        var p = await m.E.ProductoAsync(m.T, "DEU-1", 20m, existencia: 20m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente con adeudo");

        // Sin pagar nada: devolver no deja dinero que reembolsar ni saldo a favor.
        var sinPagar = await m.VenderAsync([new(p, 5m)], cliente);
        var l1 = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{sinPagar}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var r = await m.DevolverAutorizadaAsync(sinPagar, [EscenarioCorrecciones.Linea(l1, 2m)], "saldoFavor");
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var desglose = r.Cuerpo.GetProperty("desglose");
        Assert.Equal((40m, 40m, 0m, 0m), (Dec(r, "importeDevolucion"), desglose.GetProperty("absorbidoPorSaldoPendiente").GetDecimal(), desglose.GetProperty("aPagosDeCaja").GetDecimal(), desglose.GetProperty("aResolver").GetDecimal()));
        Assert.Equal(0m, await m.SaldoFavorAsync(cliente));
        Assert.Equal(1, await m.E.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{sinPagar}') AND saldo_por_pagar = 60 AND importe_devuelto = 40"));

        // Pagado en parte: 100 de venta, 40 pagados; se devuelven 80: 60 absorbe el saldo y solo 20 (lo pagado) pasa a saldo a favor.
        var parcial = await m.VenderAsync([new(p, 5m)], cliente);
        await m.CobrarAsync(parcial, 40m);
        var l2 = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{parcial}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var mixta = await m.DevolverAutorizadaAsync(parcial, [EscenarioCorrecciones.Linea(l2, 4m)], "saldoFavor");
        Assert.True(mixta.Estado == HttpStatusCode.Created, mixta.Texto);
        Assert.Equal((80m, 60m, 20m, 20m), (Dec(mixta, "importeDevolucion"), mixta.Cuerpo.GetProperty("desglose").GetProperty("absorbidoPorSaldoPendiente").GetDecimal(),
            mixta.Cuerpo.GetProperty("desglose").GetProperty("aPagosDeCaja").GetDecimal(), mixta.Cuerpo.GetProperty("saldoFavor").GetProperty("importe").GetDecimal()));
        Assert.Equal(20m, await m.SaldoFavorAsync(cliente));

        // Con reembolso, lo pagado necesita la caja: aquí responde ven.operacion.requiere_caja con lo que habría que devolver y no guarda nada.
        var pagada = await m.VenderAsync([new(p, 5m)], cliente);
        await m.CobrarAsync(pagada, 100m);
        var l3 = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{pagada}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var caja = await m.DevolverAutorizadaAsync(pagada, [EscenarioCorrecciones.Linea(l3, 1m)], "reembolso");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.operacion.requiere_caja", 20m), (caja.Estado, caja.Codigo, Dec(caja, "importeAReembolsar")));
        Assert.Equal(2, await m.E.ContarAsync("ven_devolucion"));

        // Saldo a favor solo con cliente identificado.
        var mostrador = await m.VenderAsync([new(p, 1m)]);
        var l4 = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{mostrador}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        Assert.Equal("ven.devolucion.cliente_no_identificado", (await m.DevolverAsync(mostrador, 1, [EscenarioCorrecciones.Linea(l4, 1m)], "saldoFavor")).Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_4_una_venta_a_credito_baja_primero_el_adeudo_de_FIN_y_la_cancelacion_cancela_su_documento_por_cobrar()
    {
        using var m0 = Mundo(await MundoAsync());
        var m = m0.M;
        var p = await m.E.ProductoAsync(m.T, "CRE-1", 10m, existencia: 50m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente a crédito");
        _ = await m.E.LineaOkAsync(m.AdminFin, cliente, 5000m, 30);
        var doc = await m.VenderAsync([new(p, 10m)], cliente, aCredito: true);
        var l = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        Assert.Equal(100m, await m.SaldoFinAsync(doc));

        var r = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(l, 3m)], "saldoFavor");
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal((30m, 30m, 0m), (Dec(r, "importeDevolucion"), r.Cuerpo.GetProperty("desglose").GetProperty("absorbidoPorCredito").GetDecimal(), r.Cuerpo.GetProperty("desglose").GetProperty("aPagosDeCaja").GetDecimal()));
        Assert.Equal(70m, await m.SaldoFinAsync(doc));
        Assert.Equal(0m, await m.SaldoFavorAsync(cliente));

        // Cancelar una venta a crédito sin devoluciones cancela su documento por cobrar y regresa todo el inventario.
        var otra = await m.VenderAsync([new(p, 4m)], cliente, aCredito: true);
        var antes = await m.E.ExistenciaAsync(p, m.T.Almacen);
        var cancelada = await m.CancelarAutorizadaAsync(otra);
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);
        Assert.Equal(antes + 4m, await m.E.ExistenciaAsync(p, m.T.Almacen));
        Assert.Equal(0m, await m.SaldoFinAsync(otra));
        await EscenarioInventarios.AssertSaldosIgualesALosMovimientosAsync(m.E);
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_4_venta_a_credito_con_abono_de_FIN_la_devolucion_baja_el_adeudo_y_el_resto_es_saldo_a_favor()
    {
        using var m0 = Mundo(await MundoAsync());
        var m = m0.M;
        var p = await m.E.ProductoAsync(m.T, "CRE-2", 100m, existencia: 50m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente con abonos");
        _ = await m.E.LineaOkAsync(m.AdminFin, cliente, 5000m, 30);
        await m.E.SerieDeAbonosAsync(m.T.Admin);
        var doc = await m.VenderAsync([new(p, 10m)], cliente, aCredito: true);
        var l = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var abono = await m.E.AbonarAsync(m.AdminFin, cliente, 600m, aplicaciones: [new AplicacionDeAbonoSolicitada(await m.PorCobrarAsync(doc), 600m)]);
        Assert.True(abono.EsCorrecto, abono.Error?.Codigo);
        Assert.Equal(400m, await m.SaldoFinAsync(doc));

        // 700 devueltos: 400 bajan el adeudo y los 300 que el cliente sí pagó pasan a saldo a favor, aunque importe_pagado sea 0 (decisión 1).
        var uno = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(l, 7m)], "saldoFavor");
        Assert.True(uno.Estado == HttpStatusCode.Created, uno.Texto);
        Assert.Equal((700m, 400m, 300m), (Dec(uno, "importeDevolucion"), uno.Cuerpo.GetProperty("desglose").GetProperty("absorbidoPorCredito").GetDecimal(), uno.Cuerpo.GetProperty("saldoFavor").GetProperty("importe").GetDecimal()));
        Assert.Equal(0m, await m.SaldoFinAsync(doc));
        Assert.Equal(300m, await m.SaldoFavorAsync(cliente));

        // Los 300 restantes ya no deben nada: van completos a saldo a favor.
        var dos = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(l, 3m)], "saldoFavor");
        Assert.True(dos.Estado == HttpStatusCode.Created, dos.Texto);
        Assert.Equal((300m, 0m, 300m), (Dec(dos, "importeDevolucion"), dos.Cuerpo.GetProperty("desglose").GetProperty("absorbidoPorCredito").GetDecimal(), dos.Cuerpo.GetProperty("saldoFavor").GetProperty("importe").GetDecimal()));
        Assert.Equal(600m, await m.SaldoFavorAsync(cliente));
        await EscenarioInventarios.AssertSaldosIgualesALosMovimientosAsync(m.E);
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_5_la_pieza_vuelve_a_un_almacen_no_vendible_con_el_costo_de_la_salida_o_no_reingresa_y_un_servicio_solo_no_reingresa()
    {
        using var m0 = Mundo(await MundoAsync());
        var m = m0.M;
        var danado = await m.E.AlmacenAsync(m.T.Admin, "DANADO", "noVendible");
        _ = await m.E.AlmacenAsync(m.T.Admin, "OTRO", "noVendible"); // con dos no vendibles, la sucursal no tiene uno por omisión
        var p = await m.E.ProductoAsync(m.T, "NOV-1", 100m, existencia: 10m, costo: 47.31m);
        var servicio = await m.E.ProductoAsync(m.T, "SRV-1", 50m, tipo: "servicio");
        var doc = await m.VenderAsync([new(p, 3m), new(servicio, 1m)]);
        Assert.True((await m.E.EntradaAsync(m.T.Admin, p, m.T.Almacen, 10m, 73.17m)).EsCorrecto);
        var ids = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas").EnumerateArray().Select(x => x.GetProperty("id").GetString()!).ToArray();
        var v = await m.VersionAsync(doc);

        Assert.Equal("ven.almacen.no_definido", (await m.DevolverAsync(doc, v, [EscenarioCorrecciones.Linea(ids[0], 1m, "noVendible")])).Codigo);
        Assert.Equal("ven.devolucion.destino_no_valido", (await m.DevolverAsync(doc, v, [EscenarioCorrecciones.Linea(ids[1], 1m, "vendible")])).Codigo);
        Assert.Equal("core.datos_invalidos", (await m.DevolverAsync(doc, v, [EscenarioCorrecciones.Linea(ids[0], 1m, null)])).Codigo);

        var r = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(ids[0], 1m, "noVendible", danado), EscenarioCorrecciones.Linea(ids[1], 1m, "noReingresa")], "reembolso");
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(7m, await m.E.ExistenciaAsync(p, m.T.Almacen) - 10m); // las 3 de la venta salieron y las 10 de la compra entraron; nada volvió al almacén vendible
        Assert.Equal(1m, await m.E.ExistenciaAsync(p, danado));
        Assert.Equal(1, await m.E.ContarAsync("inv_movimiento", $"tipo = 'entrada_devolucion_cliente' AND costo_unitario = 47.31 AND almacen_id = UUID_TO_BIN('{danado}')"));
        Assert.Equal(1, await m.E.ContarAsync("inv_movimiento", "tipo = 'entrada_devolucion_cliente'"));
        Assert.Equal(1, await m.E.ContarAsync("ven_devolucion_linea", "destino = 'noReingresa' AND movimiento_id IS NULL AND almacen_id IS NULL"));
        Assert.Equal(1, await m.E.ContarAsync("ven_devolucion_linea", $"destino = 'noVendible' AND movimiento_id IS NOT NULL AND almacen_id = UUID_TO_BIN('{danado}') AND costo_unitario = 47.31"));
        EscenarioCorrecciones.AssertSinCosto(r, CostoDeLaSalida, "73.17");
        EscenarioCorrecciones.AssertSinCosto(await m.E.ObtenerAsync($"/api/v1/ven/devoluciones/{r.Propiedad("id")}", m.Cajero), CostoDeLaSalida, "73.17");
        await EscenarioInventarios.AssertSaldosIgualesALosMovimientosAsync(m.E);
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_VEN_08_el_almacen_de_regreso_debe_ser_del_tipo_que_pide_el_destino_tambien_si_el_parametro_apunta_mal()
    {
        using var m0 = Mundo(await MundoAsync());
        var m = m0.M;
        var danado = await m.E.AlmacenAsync(m.T.Admin, "DANADO", "noVendible");
        var otraVenta = await m.E.AlmacenAsync(m.T.Admin, "VENTA2");
        var p = await m.E.ProductoAsync(m.T, "TIP-1", 100m, existencia: 10m, costo: 47.31m);
        var doc = await m.VenderAsync([new(p, 3m)]);
        var l = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas").EnumerateArray().Single().GetProperty("id").GetString()!;
        var movimientos = await m.E.ContarAsync("inv_movimiento");

        // Cruzadas con el almacén escrito en la línea (SPEC-VEN-003 §5.1).
        await AssertRechazadaAsync(EscenarioCorrecciones.Linea(l, 1m, "noVendible", m.T.Almacen));
        await AssertRechazadaAsync(EscenarioCorrecciones.Linea(l, 1m, "noVendible", otraVenta));
        await AssertRechazadaAsync(EscenarioCorrecciones.Linea(l, 1m, "vendible", danado));

        // El parámetro apunta a un almacén que ya no es no vendible: tampoco se usa.
        var puesto = await m.E.ReemplazarAsync("/api/v1/core/parametros/ven.almacen_no_vendible", m.T.Admin, new { nivel = "sucursal", valor = danado });
        Assert.True(puesto.Estado == HttpStatusCode.OK, puesto.Texto);
        await m.E.EjecutarAsync($"UPDATE inv_almacen SET tipo = 'vendible' WHERE id = UUID_TO_BIN('{danado}')");
        await AssertRechazadaAsync(EscenarioCorrecciones.Linea(l, 1m, "noVendible"));

        // El tipo correcto sigue admitido: otro almacén vendible distinto al de la salida.
        var bien = await m.CalcularDevolucionAsync(doc, [EscenarioCorrecciones.Linea(l, 1m, "vendible", otraVenta)]);
        Assert.True(bien.Estado == HttpStatusCode.OK, bien.Texto);

        async Task AssertRechazadaAsync(object linea)
        {
            var calculo = await m.CalcularDevolucionAsync(doc, [linea]);
            var registro = await m.DevolverAutorizadaAsync(doc, [linea], "reembolso");
            foreach (var r in new[] { calculo, registro })
            {
                Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
                Assert.Equal("ven.devolucion.destino_no_valido", r.Codigo);
                Assert.Contains("lineas[0].almacenId", r.Texto, StringComparison.Ordinal);
            }

            Assert.Equal(0, await m.E.ContarAsync("ven_devolucion"));
            Assert.Equal(movimientos, await m.E.ContarAsync("inv_movimiento"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_VEN003_sin_parametro_el_destino_no_vendible_va_al_unico_almacen_no_vendible_activo_y_con_cero_o_varios_se_pide_uno()
    {
        using var m0 = Mundo(await MundoAsync());
        var m = m0.M;
        var p = await m.E.ProductoAsync(m.T, "NOV-2", 100m, existencia: 10m, costo: 20m);
        var doc = await m.VenderAsync([new(p, 4m)]);
        var l = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas").EnumerateArray().Single().GetProperty("id").GetString()!;
        var v = await m.VersionAsync(doc);

        // Cero no vendibles: el error del contrato, sin tocar nada.
        var ninguno = await m.DevolverAsync(doc, v, [EscenarioCorrecciones.Linea(l, 1m, "noVendible")]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.almacen.no_definido"), (ninguno.Estado, ninguno.Codigo));

        // Uno solo: es el destino sin escribir el almacén..
        var unico = await m.E.AlmacenAsync(m.T.Admin, "UNICO", "noVendible");
        var r = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(l, 1m, "noVendible")], "reembolso");
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(1m, await m.E.ExistenciaAsync(p, unico));

        // Dos: otra vez el error; con el almacén escrito en la línea, pasa.
        _ = await m.E.AlmacenAsync(m.T.Admin, "SEGUNDO", "noVendible");
        var v2 = await m.VersionAsync(doc);
        var varios = await m.DevolverAsync(doc, v2, [EscenarioCorrecciones.Linea(l, 1m, "noVendible")]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.almacen.no_definido"), (varios.Estado, varios.Codigo));
        Assert.Equal(1, await m.E.ContarAsync("ven_devolucion"));
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_7_devolver_exige_motivo_del_tipo_autorizacion_de_una_vez_y_otra_de_nivel_superior_fuera_de_plazo()
    {
        using var m0 = Mundo(await MundoAsync());
        var m = m0.M;
        var p = await m.E.ProductoAsync(m.T, "AUT-1", 25m, existencia: 20m);
        var doc = await m.VenderAsync([new(p, 4m)]);
        var l = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        object[] una = [EscenarioCorrecciones.Linea(l, 1m)];

        var calculo = await m.CalcularDevolucionAsync(doc, una, "reembolso");
        Assert.Equal(HttpStatusCode.OK, calculo.Estado);
        var aviso = Assert.Single(calculo.Cuerpo.GetProperty("advertencias").EnumerateArray(), a => a.GetProperty("codigo").GetString() == "ven.devolucion.plazo_no_configurado");
        // IT-062: el aviso se muestra a la persona tal cual; va en palabras, sin el nombre interno del parámetro.
        Assert.Contains("días de plazo para devolver", aviso.GetProperty("mensaje").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("ven.", aviso.GetProperty("mensaje").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("devolucion_dias", aviso.GetProperty("mensaje").GetString(), StringComparison.Ordinal);
        Assert.Equal("ven.devolucion.motivo_requerido", (await m.DevolverAsync(doc, 1, una, "reembolso", motivo: m.MotivoCancelar)).Codigo);

        var pedida = await m.DevolverAsync(doc, 1, una, "reembolso");
        Assert.Equal((HttpStatusCode.PreconditionRequired, "ven.devolucion.autorizar", 25m), (pedida.Estado, pedida.Propiedad("accion"), Dec(pedida, "valorSolicitado")));
        var autorizacion = await m.AprobarSolicitudAsync(pedida);
        Assert.Equal(HttpStatusCode.Created, (await m.DevolverAsync(doc, 1, una, "reembolso", autorizaciones: [autorizacion])).Estado);

        // La misma autorización, el mismo contenido, otra devolución: ya se usó.
        var segunda = await m.DevolverAsync(doc, 2, una, "reembolso", autorizaciones: [autorizacion]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.autorizacion.no_valida"), (segunda.Estado, segunda.Codigo));
        Assert.Equal(1, await m.E.ContarAsync("ven_devolucion"));

        // Fuera de plazo: una segunda autorización, de nivel superior, por los días de retraso.
        await m.E.ParametroAsync(m.T.Admin, "ven.devolucion_dias", "sucursal", "14");
        await m.E.EjecutarAsync($"UPDATE ven_documento SET fecha_local = DATE_SUB(fecha_local, INTERVAL 20 DAY) WHERE id = UUID_TO_BIN('{doc}')");
        var tarde = await m.CalcularDevolucionAsync(doc, una, "reembolso");
        Assert.Equal((true, 14, 2), (tarde.Cuerpo.GetProperty("fueraDePlazo").GetBoolean(), tarde.Cuerpo.GetProperty("plazoDias").GetInt32(), tarde.Cuerpo.GetProperty("requiereAutorizacion").GetArrayLength()));
        var id = EscenarioVentas.NuevoId();
        var v3 = await m.VersionAsync(doc);
        var primera = await m.DevolverAsync(doc, v3, una, "reembolso", id);
        var porImporte = await m.AprobarSolicitudAsync(primera);
        var plazo = await m.DevolverAsync(doc, v3, una, "reembolso", id, [porImporte]);
        Assert.Equal((HttpStatusCode.PreconditionRequired, "ven.devolucion.autorizar_fuera_de_plazo"), (plazo.Estado, plazo.Propiedad("accion")));
        Assert.Equal(1, await m.E.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{porImporte}') AND estado = 'aprobada'")); // el 428 no gastó la primera
        var porPlazo = await m.AprobarSolicitudAsync(plazo);
        var hecha = await m.DevolverAsync(doc, v3, una, "reembolso", id, [porImporte, porPlazo]);
        Assert.True(hecha.Estado == HttpStatusCode.Created, hecha.Texto);
        Assert.Equal(1, await m.E.ContarAsync("ven_devolucion", $"id = UUID_TO_BIN('{id}') AND autorizacion_id = UUID_TO_BIN('{porImporte}') AND autorizacion_plazo_id = UUID_TO_BIN('{porPlazo}')"));

        // Repetir el identificador responde 409 con el registro; con la misma clave de idempotencia, la misma respuesta.
        var repetida = await m.DevolverAsync(doc, await m.VersionAsync(doc), una, "reembolso", id);
        Assert.Equal((HttpStatusCode.Conflict, "ven.devolucion.ya_registrada"), (repetida.Estado, repetida.Codigo));
        Assert.Equal(id, repetida.Cuerpo.GetProperty("devolucion").GetProperty("id").GetString());
        Assert.Equal(id, (await m.E.ObtenerAsync($"/api/v1/ven/devoluciones/{id}", m.Cajero)).Propiedad("id"));
        Assert.Equal(2, (await m.E.ObtenerAsync($"/api/v1/ven/devoluciones?documentoId={doc}", m.Cajero)).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 240_000)]
    public async Task IT_501_el_filtro_por_dia_incluye_el_dia_completo_en_la_zona_de_la_sucursal_y_el_detalle_trae_la_descripcion_vendida()
    {
        using var m0 = Mundo(await MundoAsync());
        var m = m0.M;
        var p = await m.E.ProductoAsync(m.T, "DIA-1", 100m, existencia: 10m, costo: 47.31m);
        var doc = await m.VenderAsync([new(p, 2m)]);
        var linea = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var r = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(linea, 1m)], "reembolso");
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var id = r.Propiedad("id");

        // BR-VEN-007: la descripción es la copiada en la línea vendida, no la que tenga hoy el catálogo; y sin costo.
        await m.E.EjecutarAsync($"UPDATE ven_documento_linea SET descripcion = 'Balata copiada al vender' WHERE id = UUID_TO_BIN('{linea}')");
        var detalle = await m.E.ObtenerAsync($"/api/v1/ven/devoluciones/{id}", m.Cajero);
        var devuelta = detalle.Cuerpo.GetProperty("lineas")[0];
        Assert.Equal((linea, 1m, "Balata copiada al vender"), (devuelta.GetProperty("lineaId").GetString(), devuelta.GetProperty("cantidad").GetDecimal(), devuelta.GetProperty("descripcion").GetString()));
        Assert.Equal(["almacenId", "cantidad", "descripcion", "destino", "importe", "lineaId", "movimientoId"], devuelta.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
        EscenarioCorrecciones.AssertSinCosto(detalle, CostoDeLaSalida);

        // La zona va 6 horas detrás de UTC: el 10 de marzo local va de las 06:00 UTC del 10 a las 06:00 UTC del 11.
        await m.E.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = 'America/Mexico_City' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");

        async Task<int> TotalAsync(string instanteUtc, string filtro)
        {
            await m.E.EjecutarAsync($"UPDATE ven_devolucion SET creado_en = '{instanteUtc}' WHERE id = UUID_TO_BIN('{id}')");
            var lista = await m.E.ObtenerAsync($"/api/v1/ven/devoluciones?{filtro}", m.Cajero);
            Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
            return lista.Cuerpo.GetProperty("total").GetInt32();
        }

        const string ElDia = "desde=2026-03-10&hasta=2026-03-10";
        Assert.Equal(0, await TotalAsync("2026-03-10 05:59:59.999", ElDia));
        Assert.Equal(1, await TotalAsync("2026-03-10 06:00:00.000", ElDia));
        Assert.Equal(1, await TotalAsync("2026-03-11 05:59:59.999", ElDia));
        Assert.Equal(0, await TotalAsync("2026-03-11 06:00:00.000", ElDia));
        Assert.Equal(1, await TotalAsync("2026-03-11 05:59:59.999", "hasta=2026-03-10"));
        Assert.Equal(0, await TotalAsync("2026-03-10 05:59:59.999", "desde=2026-03-10"));

        // Con hora, el instante se toma tal cual, como antes.
        Assert.Equal(1, await TotalAsync("2026-03-10 12:00:00.000", "hasta=2026-03-10T12:00:00Z"));
        Assert.Equal(0, await TotalAsync("2026-03-10 12:00:00.001", "hasta=2026-03-10T12:00:00Z"));

        // Los extremos del calendario no rompen la consulta.
        Assert.Equal(1, await TotalAsync("2026-03-10 12:00:00.000", "desde=0001-01-01&hasta=9999-12-31"));
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_8_si_el_evento_falla_o_falta_la_serie_de_folios_no_queda_nada_de_la_devolucion_ni_de_la_cancelacion()
    {
        var fallas = new Fallas();
        using var m0 = Mundo(await MundoAsync(fallas));
        var m = m0.M;
        var p = await m.E.ProductoAsync(m.T, "ATO-1", 100m, existencia: 10m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente de atomicidad");
        var doc = await m.VenderAsync([new(p, 2m)], cliente);
        await m.CobrarAsync(doc, 200m);
        var l = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        object[] una = [EscenarioCorrecciones.Linea(l, 1m)];
        var id = EscenarioVentas.NuevoId();
        var pedida = await m.DevolverAsync(doc, 2, una, "saldoFavor", id);
        var autorizacion = await m.AprobarSolicitudAsync(pedida);

        async Task AssertNadaAsync()
        {
            Assert.Equal(0, await m.E.ContarAsync("ven_devolucion"));
            Assert.Equal(0, await m.E.ContarAsync("ven_devolucion_linea"));
            Assert.Equal(0, await m.E.ContarAsync("inv_movimiento", "tipo = 'entrada_devolucion_cliente'"));
            Assert.Equal(0, await m.E.ContarAsync("ven_documento_linea", "cantidad_devuelta > 0"));
            Assert.Equal(0, await m.E.ContarAsync("ven_documento", "importe_devuelto > 0"));
            Assert.Equal(0m, await m.SaldoFavorAsync(cliente));
            Assert.Equal(0, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'ven.devolucion.registrada'"));
            Assert.Equal(1, await m.E.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{autorizacion}') AND estado = 'aprobada'"));
        }

        fallas.Paso = "evento";
        var conEvento = await m.DevolverAsync(doc, 2, una, "saldoFavor", id, [autorizacion]);
        Assert.True((int)conEvento.Estado >= 500, conEvento.Texto);
        fallas.Paso = null;
        await AssertNadaAsync();

        // Sin serie de folios la devolución se rechaza después de INV y FIN: todo se revierte.
        var serie = await m.E.ConsultarEscalarAsync<string>("SELECT CAST(siguiente AS CHAR) FROM core_serie_folio WHERE tipo_documento = 'ven.devolucion'");
        await m.E.EjecutarAsync("UPDATE core_serie_folio SET activa = 0 WHERE tipo_documento = 'ven.devolucion'");
        var sinSerie = await m.DevolverAsync(doc, 2, una, "saldoFavor", id, [autorizacion]);
        Assert.True(sinSerie.Estado != HttpStatusCode.Created, sinSerie.Texto);
        await AssertNadaAsync();
        await m.E.EjecutarAsync("UPDATE core_serie_folio SET activa = 1 WHERE tipo_documento = 'ven.devolucion'");
        Assert.Equal(serie, await m.E.ConsultarEscalarAsync<string>("SELECT CAST(siguiente AS CHAR) FROM core_serie_folio WHERE tipo_documento = 'ven.devolucion'"));

        // Y la misma devolución, ya sin falla, se registra con la autorización que no se gastó.
        Assert.Equal(HttpStatusCode.Created, (await m.DevolverAsync(doc, 2, una, "saldoFavor", id, [autorizacion])).Estado);

        // Cancelar con la bitácora fallando no deja nada.
        var otra = await m.VenderAsync([new(p, 2m)]);
        var existencia = await m.E.ExistenciaAsync(p, m.T.Almacen);
        var cancelacion = EscenarioVentas.NuevoId();
        var pedidaCancelar = await m.CancelarAsync(otra, 1, cancelacion);
        var autorizacionCancelar = await m.AprobarSolicitudAsync(pedidaCancelar);
        fallas.Paso = "bitacora";
        var conBitacora = await m.CancelarAsync(otra, 1, cancelacion, autorizacionCancelar);
        fallas.Paso = null;
        Assert.True((int)conBitacora.Estado >= 500, conBitacora.Texto);
        Assert.Equal(existencia, await m.E.ExistenciaAsync(p, m.T.Almacen));
        Assert.Equal(0, await m.E.ContarAsync("ven_cancelacion"));
        Assert.Equal(1, await m.E.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{otra}') AND estado = 'confirmado' AND version = 1"));
        Assert.Equal(1, await m.E.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{autorizacionCancelar}') AND estado = 'aprobada'"));
        Assert.Equal(HttpStatusCode.OK, (await m.CancelarAsync(otra, 1, cancelacion, autorizacionCancelar)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_9_un_documento_de_otra_empresa_o_sucursal_responde_404_y_los_metodos_de_edicion_no_existen()
    {
        using var m0 = Mundo(await MundoAsync());
        var m = m0.M;
        var p = await m.E.ProductoAsync(m.T, "AIS-9", 100m, existencia: 5m);
        foreach (var (empresa, sucursal) in new[] { (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId), (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId) })
        {
            var ajeno = EscenarioVentas.NuevoId();
            var cliente = EscenarioVentas.NuevoId();
            await m.E.EjecutarAsync(
                "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) "
                + $"VALUES (UUID_TO_BIN('{cliente}'), UUID_TO_BIN('{empresa}'), 'fisica', 'Cliente ajeno', 'activo', 'cliente ajeno', UTC_TIMESTAMP(3))");
            await m.E.EjecutarAsync(
                "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, "
                + "saldo_por_pagar, fecha_local, huella, creado_en) "
                + $"SELECT UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), 'XXV-', 1, 'XXV-000001', UUID_TO_BIN('{cliente}'), 'Cliente ajeno', id, 'USD', 1, 100, 0, 0, 100, 100, CURDATE(), REPEAT('a', 64), UTC_TIMESTAMP(3) "
                + "FROM core_usuario LIMIT 1");
            Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), ((await m.CancelarAsync(ajeno, 1)).Estado, (await m.CancelarAsync(ajeno, 1)).Codigo));
            var devolver = await m.DevolverAsync(ajeno, 1, [EscenarioCorrecciones.Linea(EscenarioVentas.NuevoId(), 1m)]);
            Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (devolver.Estado, devolver.Codigo));
            Assert.Equal(HttpStatusCode.NotFound, (await m.CalcularDevolucionAsync(ajeno, [EscenarioCorrecciones.Linea(EscenarioVentas.NuevoId(), 1m)])).Estado);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await m.E.ObtenerAsync($"/api/v1/ven/devoluciones/{EscenarioVentas.NuevoId()}", m.Cajero)).Estado);
        Assert.Equal(0, await m.E.ContarAsync("ven_cancelacion") + await m.E.ContarAsync("ven_devolucion"));

        // Sin permiso: 403. Sin edición ni borrado (BR-CORE-005): 405.
        var vendedor = m.T.Admin;
        Assert.Equal(HttpStatusCode.Forbidden, (await m.E.PublicarAsync("/api/v1/ven/devoluciones", vendedor, new { })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await m.E.PublicarAsync($"/api/v1/ven/documentos/{EscenarioVentas.NuevoId()}/cancelar", vendedor, new { })).Estado);
        var id = EscenarioVentas.NuevoId();
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await m.E.EliminarAsync($"/api/v1/ven/devoluciones/{id}", m.Cajero)).Estado);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await m.E.ReemplazarAsync($"/api/v1/ven/devoluciones/{id}", m.Cajero, new { })).Estado);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await m.E.EliminarAsync($"/api/v1/ven/documentos/{id}/cancelar", m.Cajero)).Estado);
        _ = p;
    }

    private static Duenio Mundo(MundoDeCorrecciones m) => new(m);

    private sealed class Duenio(MundoDeCorrecciones m) : IDisposable
    {
        public MundoDeCorrecciones M { get; } = m;

        public void Dispose() => M.E.Dispose();
    }
}
