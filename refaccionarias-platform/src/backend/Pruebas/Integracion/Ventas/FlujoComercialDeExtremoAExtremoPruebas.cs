using System.Net;
using Plataforma.Pruebas.Integracion.Automotriz;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Fiscal;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Verificacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// PI-COM-01 y PI-COM-07 contra la API y base real (IT-134). Datos ficticios; el timbrado va contra el simulador (no hay PAC elegido).
/// Fuera del alcance del servidor: la ejecución por la interfaz y el paso de SYN más allá de la bandeja de salida.
/// </summary>
public sealed class FlujoComercialDeExtremoAExtremoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task PI_COM_01_venta_de_mostrador_de_extremo_a_extremo()
    {
        using var w = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = w.E;
        var t = w.T;
        var admin = await e.ConPermisosAsync("adminpos", EscenarioCaja.PermisosDeAdministrador);
        await e.FormasAsync(admin);
        var cajero = await e.ConPermisosAsync("cajeropos", [.. MarcoDeCobro.PermisosDeCobrador, "ven.cotizacion.crear", "ven.descuento.manual", "ter.tercero.consultar"]);
        // El mundo fiscal solo mapea «EFECTIVO»; el pago real llega con las claves de forma de POS. La clave SAT es la inventada del catálogo de la prueba.
        await e.EjecutarAsync($"DELETE FROM fis_forma_pago WHERE empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        foreach (var forma in new[] { "efectivo", "tarjeta" })
        {
            await e.EjecutarAsync(
                "INSERT INTO fis_forma_pago (id, empresa_id, origen, forma_clave, clave_sat, creado_en) "
                + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'forma', '{forma}', '01', UTC_TIMESTAMP(3))");
        }

        Assert.Equal(HttpStatusCode.Created, (await e.PublicarAsync("/api/v1/core/series", t.Admin, new { tipoDocumento = "ven.cotizacion", prefijo = "S1C-", siguiente = 1, longitud = 6 })).Estado);
        await e.ParametroAsync(t.Admin, "ven.cotizacion_vigencia_dias", "sucursal", "15");
        var pieza = await e.ProductoAsync(t, "EXT-77-010", 116m, existencia: 10m, costo: 40m);
        await e.EjecutarAsync(
            "INSERT INTO fis_clave_concepto (id, empresa_id, alcance, concepto_id, clave_producto, clave_unidad, objeto_impuesto, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'concepto', UUID_TO_BIN('{pieza}'), '01010101', 'H87', '02', UTC_TIMESTAMP(3))");
        var cliente = w.Cliente;
        var condiciones = await e.ReemplazarAsync($"/api/v1/ter/terceros/{cliente}/condiciones", t.Admin, new { cliente = new { descuentoPorcentaje = 10m, version = 0 }, motivo = "Acuerdo comercial de prueba" });
        Assert.True(condiciones.Estado == HttpStatusCode.OK, condiciones.Texto);
        var turno = await e.TurnoAsync(cajero, await e.CajaAsync(admin), 500m);

        // 1. Número de parte con y sin guiones (número de referencia de AUT vinculado al producto).
        var aut = await e.AdminAutAsync("adminaut");
        var tipoParte = await e.TipoParteAsync("textremo", "tipo", false);
        var parte = await e.ParteAsync("EXT-77-010", "EXT77010", tipoParte);
        (await e.PublicarAsync("/api/v1/aut/vinculos", aut, new { conceptoId = pieza, parteReferenciaId = parte, tipoOpcion = "original" })).Es(HttpStatusCode.Created);
        foreach (var texto in new[] { "EXT-77-010", "ext77010" })
        {
            var busqueda = await e.ObtenerAsync("/api/v1/aut/busqueda?q=" + texto, t.Admin);
            Assert.True(busqueda.Estado == HttpStatusCode.OK, busqueda.Texto);
            Assert.Contains("EXT-77-010", busqueda.Texto, StringComparison.Ordinal);
        }

        // 2. Existencia, reservado y disponible.
        async Task ExistenciaAsync(decimal esperada)
        {
            var saldos = await e.ObtenerAsync($"/api/v1/inv/saldos?almacenId={t.Almacen}", t.Admin);
            Assert.True(saldos.Estado == HttpStatusCode.OK, saldos.Texto);
            var fila = saldos.Cuerpo.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("codigo").GetString() == "EXT-77-010");
            Assert.Equal((esperada, 0m, esperada), (fila.GetProperty("existencia").GetDecimal(), fila.GetProperty("reservado").GetDecimal(), fila.GetProperty("disponible").GetDecimal()));
        }

        await ExistenciaAsync(10m);

        // 3. Cotización: 2 x 116 = 232; gana el descuento del cliente (10 %) sobre el manual de 5 %, no se suman: 208.80.
        var cotizacion = EscenarioVentas.NuevoId();
        var cotizada = await EscenarioCatalogo.ConClaveAsync(e,
            HttpMethod.Post, "/api/v1/ven/cotizaciones", cajero,
            new { cotizacionId = cotizacion, clienteId = cliente, lineas = new[] { new { lineaId = EscenarioVentas.NuevoId(), conceptoId = pieza, cantidad = 2m, descuentoManual = 5m } }, totalEsperado = 208.80m },
            "pi01-cot");
        Assert.True(cotizada.Estado == HttpStatusCode.Created, cotizada.Texto);
        Assert.StartsWith("S1C-", cotizada.Propiedad("folio"), StringComparison.Ordinal);
        // Vigencia exacta: el día del reloj del escenario (2026-11-30) más los 15 días del parámetro.
        Assert.StartsWith("2026-12-15", cotizada.Propiedad("vigenteHasta"), StringComparison.Ordinal);
        var lineaCotizada = cotizada.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        await ExistenciaAsync(10m);

        // 4 a 6. Se convierte y se cobra con pago mixto: tarjeta 100 y efectivo 200 sobre 208.80, cambio 91.20.
        var venta = EscenarioVentas.NuevoId();
        var cuerpo = new
        {
            documentoId = venta,
            clienteId = cliente,
            cotizacionId = cotizacion,
            lineas = new[] { new { lineaId = Guid.Parse(venta), conceptoId = pieza, cantidad = 2m, cotizacionLineaId = lineaCotizada } },
            totalEsperado = 208.80m,
            aCredito = false,
            pagos = new[] { MarcoDeCobro.Pago("tarjeta", 100m, "APR-134"), MarcoDeCobro.Pago("efectivo", 200m) },
        };
        var confirmada = await EscenarioCatalogo.ConClaveAsync(e, HttpMethod.Post, "/api/v1/pos/ventas", cajero, cuerpo, "pi01-venta");
        Assert.True(confirmada.Estado == HttpStatusCode.Created, confirmada.Texto);
        Assert.Equal(91.20m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(cambio) FROM pos_pago"));
        Assert.Equal(2, await e.ContarAsync("pos_pago", $"turno_id = UUID_TO_BIN('{turno}') AND pagado_id = UUID_TO_BIN('{venta}')"));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{venta}') AND folio_serie = 'S1V-' AND folio_numero = 1 AND total = 208.80 AND saldo_por_pagar = 0 AND origen_id = UUID_TO_BIN('{cotizacion}')"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", "cantidad = 2 AND descuento_tipo = 'cliente' AND descuento_porcentaje = 10 AND costo_unitario = 40 AND importe = 208.80"));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"tipo = 'salida_venta' AND origen_id = UUID_TO_BIN('{venta}')"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ven.documento.confirmado'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'ven_documento' AND entidad_id = UUID_TO_BIN('{venta}') AND accion = 'confirmar'"));
        await ExistenciaAsync(8m);

        // 7. Factura contra el simulador: un comprobante en cola, timbrado, y el segundo intento devuelve el mismo.
        var comprobante = Guid.CreateVersion7();
        var version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM ven_documento WHERE id = UUID_TO_BIN('{venta}')");
        var factura = await w.FacturarAsync(venta, comprobante, "pi01-factura", version);
        Assert.True(factura.Estado == HttpStatusCode.Created, factura.Texto);
        Assert.Equal(1, await e.ContarAsync("fis_cola"));
        _ = await w.ProcesarAsync();
        Assert.Equal("timbrado", await w.EstadoAsync(comprobante));
        var otraVez = await w.FacturarAsync(venta, comprobante, "pi01-factura", version);
        Assert.True(otraVez.Estado == factura.Estado, otraVez.Texto);
        Assert.Equal(factura.Propiedad("id"), otraVez.Propiedad("id"));
        // Reintento con otra clave y otro identificador: la venta ya está amparada, devuelve la misma factura sin crear ni enviar otra (BR-FIS-002).
        var conOtraClave = await w.FacturarAsync(venta, Guid.CreateVersion7(), "pi01-factura-otra", version);
        Assert.True(conOtraClave.Estado == HttpStatusCode.OK, conOtraClave.Texto);
        Assert.True(conOtraClave.Cuerpo.GetProperty("yaExistia").GetBoolean(), conOtraClave.Texto);
        Assert.Equal(factura.Propiedad("id"), conOtraClave.Cuerpo.GetProperty("comprobante").GetProperty("id").GetString());
        _ = await w.ProcesarAsync();
        Assert.Equal(1, await e.ContarAsync("fis_comprobante"));
        Assert.Equal(1, await e.ContarAsync("fis_cola"));
        Assert.Single(w.Espia.Enviadas);

        // 8. Ficha del cliente: cotización, venta y factura.
        var historial = await e.ObtenerAsync($"/api/v1/ter/terceros/{cliente}/historial", await e.ConPermisosAsync("jefepos", "ter.tercero.consultar", "fis.comprobante.consultar", "ven.venta.crear", "ven.cotizacion.crear", "rep.ventas.consultar", "ven.cotizacion.consultar_todas"));
        Assert.True(historial.Estado == HttpStatusCode.OK, historial.Texto);
        var tipos = historial.Cuerpo.GetProperty("secciones").EnumerateArray()
            .SelectMany(s => s.GetProperty("elementos").EnumerateArray()).Select(x => x.GetProperty("tipo").GetString()).ToList();
        Assert.Contains("venta", tipos);
        Assert.Contains("cotizacion", tipos);
        Assert.Contains("factura", tipos);

        // 9. Corte: fondo 500 + efectivo 200 - cambio 91.20 = 608.80; tarjeta 100.
        var actual = await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", cajero);
        var corte = await e.CorteAsync(cajero, turno, actual.Cuerpo.GetProperty("version").GetInt32(), 608.80m, tarjeta: 100m);
        Assert.True(corte.Estado is HttpStatusCode.OK or HttpStatusCode.Created, corte.Texto);
        var esperado = corte.Cuerpo.GetProperty("corte").GetProperty("esperado");
        Assert.Equal((608.80m, 100m), (esperado.Importe("efectivo"), esperado.Importe("tarjeta")));

        // 10. Saldo = suma de movimientos.
        await EscenarioInventarios.AssertSaldosIgualesALosMovimientosAsync(e);

        // SPEC-CORE-002 (IT-137): con datos reales de VEN y FIS, «verificar-datos» pasa; una corrupción por comprobación.
        await VerificarDatosPruebas.ExigirSanosAsync(
            e.Cadena, ["ven", "fis"], "pasa  ven.totales: revisados=1", "pasa  ven.folios.ven_cotizacion: revisados=1", "pasa  fis.documentos.una_vez: revisados=1", "pasa  fis.timbrados.xml: revisados=1",
            "pasa  fis.huerfanas.fis_cola.comprobante_id: revisados=1");
        await e.EjecutarAsync("UPDATE ven_documento_linea SET base = base + 1, cantidad_devuelta = 1");
        await e.EjecutarAsync("UPDATE ven_documento SET saldo_por_pagar = 1, estado = 'cancelado'");
        await e.EjecutarAsync("UPDATE core_serie_folio SET siguiente = 1, folios_emitidos = 0 WHERE tipo_documento = 'ven.documento'");
        await e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; UPDATE ven_cotizacion_linea SET cotizacion_id = UUID_TO_BIN(UUID()); SET FOREIGN_KEY_CHECKS = 1");
        await e.EjecutarAsync("UPDATE fis_comprobante SET estado = 'cancelado'");
        await e.EjecutarAsync("UPDATE fis_comprobante_xml SET contenido = CONCAT(contenido, ' ') WHERE tipo = 'timbrado'");
        await e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; UPDATE fis_cola SET comprobante_id = UUID_TO_BIN(UUID()); SET FOREIGN_KEY_CHECKS = 1");
        await VerificarDatosPruebas.ExigirFallasAsync(
            e.Cadena, "ven.totales", "ven.saldos", "ven.devoluciones.cantidades", "ven.cancelaciones", "ven.folios.ven_documento", "ven.huerfanas.ven_cotizacion_linea.cotizacion_id",
            "fis.documentos.una_vez", "fis.timbrados.xml", "fis.huerfanas.fis_cola.comprobante_id");
    }

    [Fact(Timeout = 280_000)]
    public async Task PI_COM_07_una_falla_despues_de_crear_la_cuenta_por_cobrar_real_no_deja_venta_ni_movimiento_ni_deuda_ni_folio_ni_evento()
    {
        var fallas = new Fallas();
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto, fallas);
        var e = m.E;
        var fin = await e.UsuarioFinAsync("finanzas");
        var cliente = await e.ClienteAsync(fin, "Flotilla Ficticia del Poniente");
        await e.LineaOkAsync(fin, cliente, 900m, 15);
        _ = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var documento = EscenarioVentas.NuevoId();
        var cuerpo = new { documentoId = documento, clienteId = cliente, lineas = new[] { new { lineaId = Guid.Parse(documento), conceptoId = m.Producto, cantidad = 3m } }, totalEsperado = 300m, aCredito = true };
        Task<RespuestaHttp> VenderAsync(string clave) => EscenarioCatalogo.ConClaveAsync(e, HttpMethod.Post, "/api/v1/pos/ventas", m.Cajero, cuerpo, clave);
        async Task<decimal> DeudaAsync() => (await e.ObtenerAsync($"/api/v1/fin/creditos/{cliente}", fin)).Cuerpo.GetProperty("saldo").GetDecimal();
        async Task<int> PorCobrarAsync() => (await e.ObtenerAsync($"/api/v1/fin/por-cobrar?terceroId={cliente}", fin)).Cuerpo.GetProperty("datos").GetArrayLength();
        var antes = (await e.ContarAsync("syn_bandeja_salida"), await e.ContarAsync("core_bitacora"), await e.ContarAsync("inv_movimiento"));
        var clavesAntes = await e.ContarAsync("core_idempotencia");

        // Todos estos pasos van después (o antes, «inv») de que FIN real escribe, dentro de la misma transacción.
        foreach (var paso in new[] { "inv", "folio", "bitacora", "evento" })
        {
            fallas.Paso = paso;
            fallas.Limpiar();
            var r = await VenderAsync("pi07-" + paso);
            Assert.True(r.Estado == HttpStatusCode.InternalServerError, paso + ": " + r.Texto);
            Assert.Contains(paso, fallas.Llamadas.Select(x => x.StartsWith("evento:", StringComparison.Ordinal) ? "evento" : x));
            Assert.True((await e.ContarAsync("ven_documento"), await e.ContarAsync("pos_pago")) == (0, 0), paso);
            Assert.True((await e.ContarAsync("syn_bandeja_salida"), await e.ContarAsync("core_bitacora"), await e.ContarAsync("inv_movimiento")) == antes, paso);
            Assert.True(await e.ExistenciaAsync(m.Producto, m.T.Almacen) == 50m, paso);
            Assert.True(await e.FolioSiguienteAsync() == 1L, paso);
            Assert.True((await PorCobrarAsync(), await DeudaAsync()) == (0, 0m), paso);
            Assert.True(await e.ContarAsync("core_idempotencia") == clavesAntes, paso + ": quedó la clave de idempotencia");
        }

        fallas.Paso = null;
        var bien = await VenderAsync("pi07-final");
        Assert.True(bien.Estado == HttpStatusCode.Created, bien.Texto);
        Assert.Equal("S1V-000001", bien.Propiedad("folio"));
        Assert.Equal((1, 300m), (await PorCobrarAsync(), await DeudaAsync()));
        Assert.Equal(clavesAntes + 1, await e.ContarAsync("core_idempotencia"));
        await EscenarioInventarios.AssertSaldosIgualesALosMovimientosAsync(e);
    }
}
