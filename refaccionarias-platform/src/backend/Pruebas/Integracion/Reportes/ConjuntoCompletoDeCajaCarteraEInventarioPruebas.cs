using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Finanzas.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 2, SPEC-REP-001 §2.3, §2.4 y §2.6 (I3 a I11) sobre UN conjunto armado solo por la API y los casos de uso. Todo ficticio; cada producto vale 127.60 con costo 12.3456 salvo los de inventario.
/// Caja 1, T1 (cajero, fondo 100.55): venta S1 de 3 piezas (efectivo 150.30 + tarjeta 232.50) y S2 de 1 (efectivo 127.60); se corta, se reabre, retira 20.10 y se corta de nuevo.
/// Caja 2, T2 (atiende, fondo 50.25): reembolsa 127.60 en efectivo de una devolución de S1 (turno distinto al de la venta) y cobra dos abonos: 100.30 en efectivo con aplicación explícita al documento D2 y
/// 50.15 en tarjeta sin aplicación. Caja 3, T3 (otro): turno abierto con una venta de 127.60. A crédito: D1 (3) y D2 (2) para el cliente 1 y D3 (1) para el cliente 2.
/// Inventario: REP-T (traspaso recibido de 4 y otro enviado de 2), REP-R (reservas), REP-N (negativo regularizado en parte) y REP-M (negativo regularizado por completo).
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed partial class ConjuntoCompletoDeCajaCarteraEInventarioPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private static decimal D(JsonElement e, string p) => e.GetProperty(p).GetDecimal();

    private static JsonElement Fila(JsonElement r, string codigo, string? almacen = null) =>
        r.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("codigo").GetString() == codigo && (almacen is null || x.GetProperty("almacen").GetString() == almacen));

    private static string N(decimal d) => d.ToString(CultureInfo.InvariantCulture);

    private sealed record Mundo(
        MarcoDeCobro M, string Fin, string Atiende, string Gerente, string Auditor, string Producto, string C1, string C2, string T1, string T2, string T3, string Caja3, string Hoy,
        string Admin, string Bodega, string PT, string PR, string PN, string PM, string DocS1)
    {
        public EscenarioDeSesion E => M.E;

        public Task<RespuestaHttp> VerAsync(string reporte, string token, string consulta = "") =>
            E.ObtenerAsync($"/api/v1/rep/{reporte}?desde={Hoy}&hasta={Hoy}{consulta}", token);

        public Task<RespuestaHttp> VerAhoraAsync(string reporte, string token, string consulta = "") =>
            E.ObtenerAsync($"/api/v1/rep/{reporte}{(consulta.Length > 0 ? "?" + consulta.TrimStart('&') : string.Empty)}", token);
    }

    private static string PagoDe(RespuestaHttp venta, string forma) =>
        venta.Cuerpo.GetProperty("pagos").EnumerateArray().Single(p => p.GetProperty("formaPagoId").GetString() == forma).GetProperty("pagoId").GetString()!;

    private static Task<RespuestaHttp> VenderAsync(MarcoDeCobro m, string token, string doc, string producto, decimal cantidad, decimal total, IEnumerable<object>? pagos, string? cliente = null, bool aCredito = false) =>
        m.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/ventas", token,
            new { documentoId = doc, clienteId = cliente, lineas = new[] { new { lineaId = doc, conceptoId = producto, cantidad } }, totalEsperado = total, aCredito, pagos = pagos?.ToList() }, "v-" + doc);

    private static Task<RespuestaHttp> AbonarAsync(MarcoDeCobro m, string token, string cliente, IEnumerable<object> pagos, object[]? aplicaciones = null) =>
        m.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/pos/cobros", token,
            new { documentoTipo = "fin.abono", documentoId = Guid.CreateVersion7(), pagos = pagos.ToList(), abono = new { terceroId = cliente, aplicaciones } }, "ab-" + Guid.NewGuid());

    private async Task<Mundo> MundoAsync(bool dejarReabierto = false)
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var fin = await e.UsuarioFinAsync("finanzas");
        await e.SerieDeAbonosAsync(fin);
        var atiende = await e.ConPermisosAsync("atiende", [.. EscenarioVentas.Todos.Concat(MarcoDeCobro.PermisosDeCobrador).Concat(["ven.venta.cancelar", "ven.devolucion.registrar", PermisosDeFinanzas.AbonoRegistrar]).Distinct()]);
        var aprueba = await e.ConPermisosAsync("aprueba", "ven.cancelacion.autorizar", "ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo");
        var gerente = await e.ConPermisosAsync("repgerente", "rep.caja.consultar", "rep.ventas.consultar", "rep.inventario.consultar", "cat.costo.consultar");
        var auditor = await e.ConPermisosAsync("repauditor", "rep.caja.consultar", "rep.ventas.consultar", "rep.inventario.consultar", "cat.costo.consultar", "pos.corte.autorizar_diferencia");
        await e.SerieAsync(m.T.Admin, "ven.devolucion");
        var motivoDevolucion = EscenarioVentas.NuevoId();
        await e.EjecutarAsync($"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivoDevolucion}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'R1', 'Motivo R1', 'devolucionVenta', 1, UTC_TIMESTAMP(3))");
        var motivoCaja = await EscenarioCaja.MotivoAsync(e, m.Admin);
        var c1 = await e.ClienteAsync(fin, "Cliente Ficticio Uno");
        var c2 = await e.ClienteAsync(fin, "Cliente Ficticio Dos");
        _ = await e.LineaOkAsync(fin, c1, 5000m, 30);
        _ = await e.LineaOkAsync(fin, c2, 900.10m, 15);
        var producto = await e.ProductoAsync(m.T, "REP-X", 127.60m, existencia: 100m, costo: 12.3456m);

        var caja3 = await e.CajaAsync(m.Admin, "C3");
        var t1 = await e.TurnoAsync(m.Cajero, m.Caja1, 100.55m);
        var t2 = await e.TurnoAsync(atiende, m.Caja2, 50.25m);
        var t3 = await e.TurnoAsync(m.Otro, caja3);
        var s1 = EscenarioVentas.NuevoId();
        var v1 = await VenderAsync(m, m.Cajero, s1, producto, 3m, 382.80m, [MarcoDeCobro.Pago("efectivo", 150.30m), MarcoDeCobro.Pago("tarjeta", 232.50m, "T-1")]);
        Assert.True(v1.Estado == HttpStatusCode.Created, v1.Texto);
        var v2 = await VenderAsync(m, m.Cajero, EscenarioVentas.NuevoId(), producto, 1m, 127.60m, [MarcoDeCobro.Pago("efectivo", 127.60m)]);
        Assert.True(v2.Estado == HttpStatusCode.Created, v2.Texto);
        var v3 = await VenderAsync(m, m.Otro, EscenarioVentas.NuevoId(), producto, 1m, 127.60m, [MarcoDeCobro.Pago("efectivo", 127.60m)]);
        Assert.True(v3.Estado == HttpStatusCode.Created, v3.Texto);
        foreach (var (cliente, cantidad, total) in new[] { (c1, 3m, 382.80m), (c1, 2m, 255.20m), (c2, 1m, 127.60m) })
        {
            var credito = await VenderAsync(m, atiende, EscenarioVentas.NuevoId(), producto, cantidad, total, null, cliente, aCredito: true);
            Assert.True(credito.Estado == HttpStatusCode.Created, credito.Texto);
        }

        // Dos abonos en la caja 2: uno aplicado a un documento y otro que FIN reparte solo.
        var d2 = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fin_documento_cobrar WHERE importe = 255.20");
        var a1 = await AbonarAsync(m, atiende, c1, [MarcoDeCobro.Pago("efectivo", 100.30m)], [new { documentoPorCobrarId = d2, importe = 100.30m }]);
        Assert.True(a1.Estado == HttpStatusCode.Created, a1.Texto);
        var a2 = await AbonarAsync(m, atiende, c1, [MarcoDeCobro.Pago("tarjeta", 50.15m, "AB-1")]);
        Assert.True(a2.Estado == HttpStatusCode.Created, a2.Texto);

        // Reembolso de una devolución real de S1, en el turno de quien atiende (T2) y no en el de la venta (T1).
        var version = v1.Cuerpo.GetProperty("version").GetInt32();
        var operacion = Guid.CreateVersion7().ToString();
        object Cuerpo(string[]? aut) => new
        {
            tipo = "devolucion",
            operacionId = operacion,
            documentoId = s1,
            motivoId = motivoDevolucion,
            observaciones = "Prueba",
            version,
            lineas = new[] { new { lineaId = s1, cantidad = 1m, destino = "vendible" } },
            reembolsos = new[] { new { pagoId = Guid.Parse(operacion), compensaAPagoId = PagoDe(v1, "efectivo"), formaPagoId = "efectivo", importe = 127.60m } },
            autorizacionIds = aut,
        };
        var pedida = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/reembolsos", atiende, Cuerpo(null), "r-" + operacion);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", aprueba, new { motivo = "Autorizado en la prueba" })).Estado);
        var reembolso = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/reembolsos", atiende, Cuerpo([solicitud]), "r2-" + operacion);
        Assert.True(reembolso.Estado == HttpStatusCode.Created, reembolso.Texto);
        Assert.Equal(t2, reembolso.Propiedad("turnoId"));

        // T1: corte, reapertura, un retiro y corte nuevo.
        async Task<int> VersionAsync(string turno) => (await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", m.Cajero)).Cuerpo.GetProperty("version").GetInt32();
        var primero = await e.CorteAsync(m.Cajero, t1, await VersionAsync(t1), 378.45m, 232.50m);
        Assert.True((int)primero.Estado is 200 or 201, primero.Texto);
        var abre = await e.PublicarAsync($"/api/v1/pos/turnos/{t1}/reabrir", m.Supervisor, new { motivo = "Faltó un retiro", version = await VersionAsync(t1) });
        Assert.True(abre.Estado == HttpStatusCode.OK, abre.Texto);

        var admin = await e.AdminAsync("invadmin");
        var bodega = await e.AlmacenAsync(admin, "BODEGA");
        var pt = await e.ProductoAsync(m.T, "REP-T", 61.45m, existencia: 10m, costo: 8.1234m);
        var pr = await e.ProductoAsync(m.T, "REP-R", 33.33m, existencia: 20m, costo: 5.5555m);
        var pn = await e.ProductoAsync(m.T, "REP-N", 20.20m, existencia: 3m, costo: 4.4444m);
        var pm = await e.ProductoAsync(m.T, "REP-M", 18.18m, existencia: 2m, costo: 3.3333m);
        var mundo = new Mundo(m, fin, atiende, gerente, auditor, producto, c1, c2, t1, t2, t3, caja3, DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), admin, bodega, pt, pr, pn, pm, s1);
        if (dejarReabierto)
        {
            return mundo;
        }

        var retiro = await e.MovimientoAsync(m.Cajero, t1, "retiro", 20.10m, motivoCaja);
        Assert.Equal(HttpStatusCode.Created, retiro.Estado);
        var segundo = await e.CorteAsync(m.Cajero, t1, await VersionAsync(t1), 358.35m, 232.50m);
        Assert.True((int)segundo.Estado is 200 or 201, segundo.Texto);
        var cierreT2 = await e.CorteAsync(atiende, t2, (await e.ObtenerAsync($"/api/v1/pos/turnos/{t2}", m.Supervisor)).Cuerpo.GetProperty("version").GetInt32(), 22.95m, 50.15m);
        Assert.True((int)cierreT2.Estado is 200 or 201, cierreT2.Texto);

        await InventarioAsync(mundo);
        return mundo;
    }

    private static async Task InventarioAsync(Mundo w)
    {
        var e = w.E;
        var admin = w.Admin;
        await e.SerieAsync(admin, "inv.traspaso");
        await e.SerieAsync(admin, "inv.ajuste");
        var solicita = await e.UsuarioConLimiteAsync("tsolicita", [PermisosDeInventarios.TraspasoSolicitar], null);
        var autoriza = await e.UsuarioConLimiteAsync("tautoriza", [PermisosDeInventarios.TraspasoAutorizar], null);
        var recibe = await e.UsuarioConLimiteAsync("trecibe", [PermisosDeInventarios.TraspasoRecibir, PermisosDeInventarios.ExistenciaConsultar], null);
        var almacen = w.M.T.Almacen;

        async Task<(string Id, JsonElement Enviado)> TraspasoAsync(decimal cantidad)
        {
            var alta = await e.PublicarAsync("/api/v1/inv/traspasos", solicita, new { almacenOrigenId = almacen, almacenDestinoId = w.Bodega, motivo = "Surtir bodega", lineas = new[] { new { conceptoId = w.PT, cantidad } } });
            Assert.Equal(HttpStatusCode.Created, alta.Estado);
            var id = alta.Propiedad("id")!;
            Assert.Equal("autorizado", (await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/autorizar", autoriza, new { version = 1 })).Propiedad("estado"));
            var envia = await e.PublicarAsync($"/api/v1/inv/traspasos/{id}/enviar", solicita, new { version = 2 });
            Assert.Equal("enviado", envia.Propiedad("estado"));
            return (id, envia.Cuerpo.Clone());
        }

        var (primero, enviado) = await TraspasoAsync(4m);
        var lineaId = enviado.GetProperty("lineas")[0].GetProperty("id").GetString();
        Assert.Equal("recibido", (await e.PublicarAsync($"/api/v1/inv/traspasos/{primero}/recibir", recibe, new { lineas = new[] { new { lineaId, cantidadRecibida = 4, cantidadDanada = 0 } }, version = 3 })).Propiedad("estado"));
        _ = await TraspasoAsync(2m);   // queda en tránsito

        // Reservas: una sin vigencia con 2 consumidas y otra con vigencia de un día.
        var origen1 = new OrigenDocumento("ven.pedido_linea", Guid.NewGuid(), Guid.NewGuid());
        var origen2 = new OrigenDocumento("ven.pedido_linea", Guid.NewGuid(), Guid.NewGuid());
        Assert.True((await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ReservarAsync(origen1, Guid.Parse(w.PR), Guid.Parse(almacen), 6m, null, false, CancellationToken.None))).EsCorrecto);
        Assert.True((await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ReservarAsync(origen2, Guid.Parse(w.PR), Guid.Parse(almacen), 3m, e.Reloj.Ahora.AddDays(1), false, CancellationToken.None))).EsCorrecto);
        var consumo = await e.ComoAsync(admin, s => s.GetRequiredService<IReservas>().ConsumirReservaAsync(origen1, new OrigenDocumento("tal.entrega_refaccion", Guid.NewGuid(), Guid.NewGuid()), "salida_consumo_orden", 2m, CancellationToken.None));
        Assert.True(consumo.EsCorrecto, consumo.Error?.Mensaje);

        // Negativos: REP-N queda en -1 con 1 de 2 regularizada; REP-M se regulariza por completo.
        var sup = await e.UsuarioAsync("invsup", PermisosDeInventarios.NegativoAutorizar);
        await e.NegativoPermitidoAsync(admin, true);
        foreach (var (producto, cantidad) in new[] { (w.PN, 5m), (w.PM, 5m) })
        {
            var origen = EscenarioInventarios.Linea("ven.documento_linea");
            var pide = await Assert.ThrowsAsync<Plataforma.Core.Contratos.RequiereAutorizacionException>(() => e.SalidaAsync(admin, producto, almacen, cantidad, origen));
            Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{pide.Solicitud.SolicitudId}/aprobar", sup, new { motivo = "Cliente de confianza" })).Estado);
            var ok = await e.SalidaAsync(admin, producto, almacen, cantidad, origen, pide.Solicitud.SolicitudId);
            Assert.True(ok.EsCorrecto, ok.Error?.Mensaje);
        }

        Assert.True((await e.EntradaAsync(admin, w.PN, almacen, 1m, 4.4444m)).EsCorrecto);
        Assert.True((await e.EntradaAsync(admin, w.PM, almacen, 5m, 3.3333m)).EsCorrecto);
    }

    [Fact(Timeout = 600_000)]
    public async Task AC_REP_001_I4_I5_I6_I7_con_reembolso_real_en_otro_turno_abonos_y_un_turno_reabierto_y_vuelto_a_cortar()
    {
        var w = await MundoAsync();
        using var marco = w.M;
        var e = w.E;

        // Cortes (I5): T1 cerrado dos veces (el primero anulado), T2 cerrado y T3 abierto sin cifras.
        var cortes = await w.VerAsync("cortes", w.Gerente);
        Assert.True(cortes.Estado == HttpStatusCode.OK, cortes.Texto);
        var filas = cortes.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(3, filas.Count);
        var t1 = filas.Single(f => D(f, "fondoInicial") == 100.55m);
        Assert.Equal(590.85m, D(t1, "esperado"));
        Assert.Equal(1, t1.GetProperty("reaperturas").GetInt32());
        var ef1 = t1.GetProperty("formas").EnumerateArray().Single(f => f.GetProperty("forma").GetString() == "efectivo");
        Assert.Equal((358.35m, 358.35m, 0m), (D(ef1, "esperado"), D(ef1, "declarado"), D(ef1, "diferencia")));
        var t2 = filas.Single(f => D(f, "fondoInicial") == 50.25m);
        Assert.Equal(73.10m, D(t2, "esperado"));
        Assert.Equal(22.95m, D(t2.GetProperty("formas").EnumerateArray().Single(f => f.GetProperty("forma").GetString() == "efectivo"), "esperado"));
        var abierto = filas.Single(f => f.GetProperty("estado").GetString() == "abierto");
        Assert.Equal(JsonValueKind.Null, abierto.GetProperty("esperado").ValueKind);
        var tot = cortes.Cuerpo.GetProperty("totales");
        Assert.Equal((3, 1, 663.95m, 0m), (tot.GetProperty("turnos").GetInt32(), tot.GetProperty("turnosAbiertos").GetInt32(), D(tot, "esperado"), D(tot, "diferencia")));

        // Cobros con el permiso de autorizar diferencias: se ven los tres turnos.
        var cobros = await w.VerAsync("cobros", w.Auditor);
        var datos = cobros.Cuerpo.GetProperty("datos").EnumerateArray().ToDictionary(f => f.GetProperty("formaPagoId").GetString()!);
        Assert.Equal((505.80m, 127.60m, 378.20m, 277.90m, 100.30m), (D(datos["efectivo"], "cobrado"), D(datos["efectivo"], "devuelto"), D(datos["efectivo"], "neto"), D(datos["efectivo"], "deVentas"), D(datos["efectivo"], "deAbonos")));
        Assert.Equal((282.65m, 0m, 232.50m, 50.15m), (D(datos["tarjeta"], "cobrado"), D(datos["tarjeta"], "devuelto"), D(datos["tarjeta"], "deVentas"), D(datos["tarjeta"], "deAbonos")));
        var t = cobros.Cuerpo.GetProperty("totales");
        Assert.Equal((660.85m, 510.40m, 150.45m), (D(t, "neto"), D(t, "deVentas"), D(t, "deAbonos")));
        Assert.Equal(D(t, "neto"), D(t, "deVentas") + D(t, "deAbonos"));

        // I7: cobros.deAbonos = Σ de los abonos registrados en el periodo, por una consulta propia a FIN.
        Assert.Equal(150.45m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe) FROM fin_abono"));
        // I6: deVentas = Σ pagos aplicados − Σ reembolsos de los documentos de venta.
        Assert.Equal(510.40m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe - cambio) FROM pos_pago WHERE pagado_tipo = 'ven.documento'"));

        // El reembolso cuenta en la caja 2 (donde se hizo) y no en la caja 1 (donde se vendió).
        var enCaja1 = await w.VerAsync("cobros", w.Auditor, $"&cajaId={w.M.Caja1}&formaPagoId=efectivo");
        Assert.Equal((277.90m, 0m), (D(enCaja1.Cuerpo.GetProperty("totales"), "cobrado"), D(enCaja1.Cuerpo.GetProperty("totales"), "devuelto")));
        var enCaja2 = await w.VerAsync("cobros", w.Auditor, $"&cajaId={w.M.Caja2}&formaPagoId=efectivo");
        Assert.Equal((127.60m, -27.30m), (D(enCaja2.Cuerpo.GetProperty("totales"), "devuelto"), D(enCaja2.Cuerpo.GetProperty("totales"), "neto")));
        // I5: esperado en efectivo = neto + fondo (+ entradas - salidas - retiros) en cada turno cerrado.
        Assert.Equal(358.35m, D(enCaja1.Cuerpo.GetProperty("totales"), "neto") + 100.55m - 20.10m);
        Assert.Equal(22.95m, D(enCaja2.Cuerpo.GetProperty("totales"), "neto") + 50.25m);

        // Sin autorizar diferencias, T3 se excluye y se avisa.
        var gerente = await w.VerAsync("cobros", w.Gerente);
        Assert.Equal(533.25m, D(gerente.Cuerpo.GetProperty("totales"), "neto"));
        Assert.Contains(gerente.Cuerpo.GetProperty("avisos").EnumerateArray(), x => x.GetProperty("codigo").GetString() == "rep.caja.turnos_abiertos_excluidos");

        // I3: lo cancelado y devuelto de ventas = lo de devoluciones, y lo reembolsado = los pagos negativos de ventas.
        var ventas = await w.VerAsync("ventas", w.Gerente);
        var devoluciones = await w.VerAsync("devoluciones", w.Gerente);
        var tv = ventas.Cuerpo.GetProperty("totales");
        Assert.Equal(127.60m, D(tv, "devuelto"));
        Assert.Equal(1276.00m, D(tv, "ventaNeta"));
        Assert.Equal(D(tv, "cancelado") + D(tv, "devuelto"), D(devoluciones.Cuerpo.GetProperty("totales"), "importe"));
        Assert.Equal(127.60m, D(devoluciones.Cuerpo.GetProperty("totales"), "reembolsado"));
        Assert.Equal(127.60m, -await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe) FROM pos_pago WHERE importe < 0 AND pagado_tipo = 'ven.documento'"));
    }

    [Fact(Timeout = 600_000)]
    public async Task AC_REP_001_turno_reabierto_sale_sin_cifras_ni_cobros_para_quien_corta_a_ciegas_y_con_ellas_para_quien_autoriza()
    {
        var w = await MundoAsync(dejarReabierto: true);
        using var marco = w.M;
        var cortes = await w.VerAsync("cortes", w.Gerente);
        var filas = cortes.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        var reabierto = filas.Single(f => D(f, "fondoInicial") == 100.55m);
        Assert.Equal("abierto", reabierto.GetProperty("estado").GetString());
        Assert.Equal(1, reabierto.GetProperty("reaperturas").GetInt32());
        foreach (var f in filas)
        {
            Assert.Equal(JsonValueKind.Null, f.GetProperty("esperado").ValueKind);
            Assert.Equal(0, f.GetProperty("formas").GetArrayLength());
        }

        Assert.Equal(3, (await w.VerAsync("cortes", w.Auditor)).Cuerpo.GetProperty("datos").GetArrayLength());
        var ciego = await w.VerAsync("cobros", w.Gerente);
        Assert.Equal(0m, D(ciego.Cuerpo.GetProperty("totales"), "neto"));
        Assert.Contains("3", ciego.Cuerpo.GetProperty("avisos")[0].GetProperty("mensaje").GetString(), StringComparison.Ordinal);
        var abierto = await w.VerAsync("cobros", w.Auditor);
        Assert.Equal(660.85m, D(abierto.Cuerpo.GetProperty("totales"), "neto"));
        var porForma = await w.VerAsync("ventas", w.Gerente, "&agrupar=formaPago");
        Assert.Equal("rep.ventas.turnos_abiertos", porForma.Cuerpo.GetProperty("codigo").GetString());
    }

    [Fact(Timeout = 600_000)]
    public async Task AC_REP_001_I7_I8_I9_el_abono_por_caja_baja_la_cartera_con_y_sin_aplicacion_y_el_vencido_se_calcula_a_la_fecha()
    {
        var w = await MundoAsync();
        using var marco = w.M;
        var e = w.E;
        var r = await w.VerAhoraAsync("cartera", w.Gerente);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var filas = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        var uno = filas.Single(f => f.GetProperty("cliente").GetString() == "Cliente Ficticio Uno");
        // 382.80 + 255.20 - 100.30 (aplicado a D2) - 50.15 (repartido por FIN) = 487.55, todo por vencer y en dos documentos.
        Assert.Equal((487.55m, 0m, 487.55m, 2L), (D(uno, "saldo"), D(uno, "vencido"), D(uno, "porVencer"), uno.GetProperty("documentos").GetInt64()));
        var dos = filas.Single(f => f.GetProperty("cliente").GetString() == "Cliente Ficticio Dos");
        Assert.Equal((127.60m, 900.10m), (D(dos, "saldo"), D(dos, "limite")));
        Assert.Equal(615.15m, D(r.Cuerpo.GetProperty("totales"), "saldo"));

        // I8: lo vendido a crédito = lo que nació como documento por cobrar. I9: saldo = importe - aplicaciones.
        Assert.Equal(765.60m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe) FROM fin_documento_cobrar"));
        Assert.Equal(765.60m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe_a_credito) FROM ven_documento WHERE importe_a_credito > 0"));
        Assert.Equal(615.15m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_documento_cobrar WHERE saldo > 0"));
        Assert.Equal(150.45m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe) FROM fin_abono_aplicacion"));
        // El abono con aplicación explícita bajó el documento D2 y el otro bajó el resto del cliente.
        Assert.Equal(154.90m, await e.ConsultarEscalarAsync<decimal>("SELECT saldo FROM fin_documento_cobrar WHERE importe = 255.20"));

        // 31 días después, los dos plazos (30 y 15) ya vencieron.
        e.Reloj.Ahora = e.Reloj.Ahora.AddDays(31);
        var tarde = await w.VerAhoraAsync("cartera", w.Gerente);
        var t = tarde.Cuerpo.GetProperty("totales");
        Assert.Equal((615.15m, 615.15m, 0m), (D(t, "saldo"), D(t, "vencido"), D(t, "porVencer")));
        foreach (var f in tarde.Cuerpo.GetProperty("datos").EnumerateArray())
        {
            Assert.Equal(D(f, "saldo"), D(f, "vencido") + D(f, "porVencer"));
        }

        // Un abono ya hecho no cambia el saldo de cobros: el reporte de cobros de hoy sigue dando 150.45 de abonos.
        Assert.Equal(150.45m, D((await w.VerAsync("cobros", w.Auditor)).Cuerpo.GetProperty("totales"), "deAbonos"));
    }

    [Fact(Timeout = 600_000)]
    public async Task AC_REP_001_I10_I11_traspasos_reservas_y_negativos_en_existencias_kardex_y_sin_movimiento()
    {
        var w = await MundoAsync();
        using var marco = w.M;
        var e = w.E;

        var ex = await w.VerAhoraAsync("existencias", w.Gerente);
        Assert.True(ex.Estado == HttpStatusCode.OK, ex.Texto);
        // Traspaso: 10 - 4 - 2 enviadas en origen, 4 en destino y 2 en tránsito (que no suman a la existencia).
        var a = Fila(ex.Cuerpo, "REP-T", "Almacén PRINCIPAL");
        var b = Fila(ex.Cuerpo, "REP-T", "Almacén BODEGA");
        Assert.Equal((4m, 8.1234m, 32.49m), (D(a, "existencia"), D(a, "costoPromedio"), D(a, "valor")));
        Assert.Equal((4m, 2m, 32.49m), (D(b, "existencia"), D(b, "enTransito"), D(b, "valor")));
        // Reservas: 20 - 2 consumidas = 18; reservado 4 + 3 = 7; disponible 11.
        var r = Fila(ex.Cuerpo, "REP-R");
        Assert.Equal((18m, 7m, 11m, 100.00m), (D(r, "existencia"), D(r, "reservado"), D(r, "disponible"), D(r, "valor")));
        // Negativo regularizado en parte y por completo.
        var n = Fila(ex.Cuerpo, "REP-N");
        Assert.Equal((-1m, -4.44m), (D(n, "existencia"), D(n, "valor")));
        Assert.True(n.GetProperty("negativa").GetBoolean());
        var m = Fila(ex.Cuerpo, "REP-M");
        Assert.Equal((2m, 6.67m), (D(m, "existencia"), D(m, "valor")));
        Assert.False(m.GetProperty("negativa").GetBoolean());
        Assert.Equal(90m, D(Fila(ex.Cuerpo, "REP-X"), "existencia"));

        // I10: el valor es la suma fila por fila, y valor = positivo + negativo.
        var filas = ex.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        foreach (var f in filas)
        {
            Assert.Equal(Math.Round(D(f, "existencia") * D(f, "costoPromedio"), 2, MidpointRounding.AwayFromZero), D(f, "valor"));
        }

        var t = ex.Cuerpo.GetProperty("totales");
        Assert.Equal(filas.Sum(f => D(f, "valor")), D(t, "valor"));
        Assert.Equal(D(t, "valor"), D(t, "valorPositivo") + D(t, "valorNegativo"));
        Assert.Equal(-4.44m, D(t, "valorNegativo"));
        Assert.Equal(16.25m, D(t, "valorEnTransito"));
        Assert.Equal(D(t, "valor"), D((await w.VerAhoraAsync("existencias", w.Gerente, $"&fecha={w.Hoy}")).Cuerpo.GetProperty("totales"), "valor"));

        // I11: kardex del día; el traspaso suma y resta en los dos almacenes y su suma da la existencia.
        var kardex = await w.VerAsync("kardex-resumido", w.Gerente);
        var ka = Fila(kardex.Cuerpo, "REP-T", "Almacén PRINCIPAL");
        Assert.Equal((0m, 10m, 6m, 4m), (D(ka, "inicial"), D(ka, "entradas"), D(ka, "salidas"), D(ka, "final")));
        var kb = Fila(kardex.Cuerpo, "REP-T", "Almacén BODEGA");
        Assert.Equal((0m, 4m, 0m, 4m), (D(kb, "inicial"), D(kb, "entradas"), D(kb, "salidas"), D(kb, "final")));
        foreach (var f in kardex.Cuerpo.GetProperty("datos").EnumerateArray())
        {
            Assert.Equal(D(f, "inicial") + D(f, "entradas") - D(f, "salidas"), D(f, "final"));
        }

        foreach (var f in kardex.Cuerpo.GetProperty("datos").EnumerateArray())
        {
            Assert.Equal(await e.ExistenciaAsync(f.GetProperty("conceptoId").GetString()!, f.GetProperty("almacenId").GetString()!), D(f, "final"));
        }

        // Sin movimiento: el traspaso no es rotación (REP-T sale sin fecha de salida) y lo que se vendió hoy no aparece.
        var sin = await w.VerAhoraAsync("sin-movimiento", w.Gerente, "&dias=1");
        Assert.Equal(JsonValueKind.Null, Fila(sin.Cuerpo, "REP-T", "Almacén PRINCIPAL").GetProperty("diasSinSalida").ValueKind);
        Assert.DoesNotContain(sin.Cuerpo.GetProperty("datos").EnumerateArray(), f => f.GetProperty("codigo").GetString() == "REP-X");

        // Negativos: REP-N con 1 de 2 regularizada; REP-M, regularizado por completo, ya no aparece.
        var negativos = await w.VerAhoraAsync("negativos", w.Gerente);
        Assert.Single(negativos.Cuerpo.GetProperty("datos").EnumerateArray());
        var neg = Fila(negativos.Cuerpo, "REP-N");
        Assert.Equal((2m, 1m, 1m, -1m), (D(neg, "cantidad"), D(neg, "regularizada"), D(neg, "pendiente"), D(neg, "existenciaActual")));

        // Reservas con contenido; con el reloj un día y medio adelante, la segunda vence.
        var reservas = await w.VerAhoraAsync("reservas", w.Gerente);
        var lista = reservas.Cuerpo.GetProperty("datos").EnumerateArray().OrderByDescending(f => D(f, "cantidad")).ToList();
        Assert.Equal((6m, 2m, 4m, false), (D(lista[0], "cantidad"), D(lista[0], "consumida"), D(lista[0], "pendiente"), lista[0].GetProperty("vencida").GetBoolean()));
        Assert.Equal((3m, 0m, 3m, false), (D(lista[1], "cantidad"), D(lista[1], "consumida"), D(lista[1], "pendiente"), lista[1].GetProperty("vencida").GetBoolean()));
        e.Reloj.Ahora = e.Reloj.Ahora.AddDays(2);
        var vencidas = await w.VerAhoraAsync("reservas", w.Gerente);
        Assert.Equal(1, vencidas.Cuerpo.GetProperty("totales").GetProperty("vencidas").GetInt32());
        Assert.Equal(2, vencidas.Cuerpo.GetProperty("datos").GetArrayLength());
    }

    [Fact(Timeout = 600_000)]
    public async Task AC_REP_001_por_agotarse_cuenta_los_productos_sin_punto_de_reorden_solo_dentro_de_los_filtros()
    {
        var w = await MundoAsync();
        using var marco = w.M;
        var e = w.E;
        await e.EjecutarAsync(
            "INSERT INTO inv_producto_almacen (id, empresa_id, sucursal_id, concepto_id, almacen_id, minimo, maximo, punto_reorden, creado_en) VALUES "
            + $"(UUID_TO_BIN('{Guid.NewGuid()}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UUID_TO_BIN('{w.PR}'), UUID_TO_BIN('{w.M.T.Almacen}'), 5, 40, 15, UTC_TIMESTAMP(3))");
        var todo = await w.VerAhoraAsync("por-agotarse", w.Gerente);
        Assert.Equal(11m, D(Fila(todo.Cuerpo, "REP-R"), "disponible"));
        Assert.Equal(29m, D(Fila(todo.Cuerpo, "REP-R"), "sugerido"));
        // Sin punto de reorden y con existencia: ATO-1, REP-X, REP-T y REP-M (REP-T en dos almacenes cuenta una vez; REP-N está en negativo).
        string Cuenta(RespuestaHttp r) => r.Cuerpo.GetProperty("avisos").EnumerateArray().Where(x => x.GetProperty("codigo").GetString() == "rep.inventario.sin_punto_reorden").Select(x => x.GetProperty("mensaje").GetString()!).SingleOrDefault() ?? "ninguno";
        Assert.StartsWith("4 ", Cuenta(todo), StringComparison.Ordinal);
        Assert.StartsWith("1 ", Cuenta(await w.VerAhoraAsync("por-agotarse", w.Gerente, "&q=REP-T")), StringComparison.Ordinal);
        Assert.StartsWith("1 ", Cuenta(await w.VerAhoraAsync("por-agotarse", w.Gerente, "&q=ATO")), StringComparison.Ordinal);
        Assert.Equal("ninguno", Cuenta(await w.VerAhoraAsync("por-agotarse", w.Gerente, "&q=REP-R")));
        Assert.Equal("ninguno", Cuenta(await w.VerAhoraAsync("por-agotarse", w.Gerente, $"&conceptoId={w.PR}")));
        Assert.StartsWith("1 ", Cuenta(await w.VerAhoraAsync("por-agotarse", w.Gerente, $"&almacenId={w.Bodega}")), StringComparison.Ordinal);
    }
}
