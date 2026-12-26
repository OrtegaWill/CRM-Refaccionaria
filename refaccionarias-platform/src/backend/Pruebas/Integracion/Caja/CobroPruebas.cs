using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>Venta con cobro, cobro de documentos, pendientes, pago y comprobante (SPEC-POS-001 §5.1, IT-044). Datos ficticios; los literales de la respuesta son propios (L4).</summary>
public sealed class CobroPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] PasosQueFallan = ["inv", "folio", "evento", "bitacora", "pos.pago", "aplicar"];

    private Task<MarcoDeCobro> PrepararAsync(Fallas? fallas = null, bool conCredito = false) => MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto, fallas, conCredito);

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_cobro_una_venta_con_pagos_mixtos_deja_documento_pagos_inventario_folio_bitacora_y_eventos_y_responde_con_el_contrato()
    {
        using var m = await PrepararAsync();
        var e = m.E;
        var turno = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var documento = EscenarioVentas.NuevoId();
        var pagoEfectivo = Guid.CreateVersion7();
        var r = await m.VenderAsync(m.Cajero, documento, 100m, [MarcoDeCobro.Pago("efectivo", 60m, id: pagoEfectivo), MarcoDeCobro.Pago("tarjeta", 40m, "APR-001")]);

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal("S1V-000001", r.Propiedad("folio"));
        Assert.Equal(turno, r.Propiedad("turnoId"));
        Assert.Equal(100m, r.Cuerpo.GetProperty("total").GetDecimal());
        Assert.Equal(100m, r.Cuerpo.GetProperty("importePagado").GetDecimal());
        Assert.Equal(0m, r.Cuerpo.GetProperty("cambio").GetDecimal());
        Assert.Equal(0m, r.Cuerpo.GetProperty("saldoPorPagar").GetDecimal());
        var pagos = r.Cuerpo.GetProperty("pagos");
        Assert.Equal(2, pagos.GetArrayLength());
        Assert.Equal(["efectivo", "tarjeta"], pagos.EnumerateArray().Select(p => p.GetProperty("formaPagoId").GetString()));
        Assert.Equal(60m, pagos[0].GetProperty("importe").GetDecimal());
        Assert.Equal(pagoEfectivo.ToString(), pagos[0].GetProperty("pagoId").GetString());
        Assert.Equal(2, await e.ContarAsync("pos_pago", $"turno_id = UUID_TO_BIN('{turno}') AND pagado_tipo = 'ven.documento' AND pagado_id = UUID_TO_BIN('{documento}')"));
        Assert.Equal(49m, await e.ExistenciaAsync(m.Producto, m.T.Almacen));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'pos.pago.registrado'"));
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'pos_pago' AND accion = 'registrar'"));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND importe_pagado = 100.00 AND saldo_por_pagar = 0"));

        // La terminal que perdió la respuesta lo consulta por el pago.
        var consulta = await e.ObtenerAsync($"/api/v1/pos/pagos/{pagoEfectivo}", m.Cajero);
        Assert.Equal((HttpStatusCode.OK, "efectivo", "ven.documento"), (consulta.Estado, consulta.Propiedad("formaPagoId"), consulta.Propiedad("documentoTipo")));
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/pos/pagos/{pagoEfectivo}", m.Otro)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/pos/pagos/{Guid.NewGuid()}", m.Cajero)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_cobro_criterio_1_si_algo_falla_en_cualquier_paso_no_queda_documento_ni_pago_ni_salida_ni_folio_ni_evento()
    {
        var fallas = new Fallas();
        using var m = await PrepararAsync(fallas);
        var e = m.E;
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var documento = EscenarioVentas.NuevoId();
        var pagos = new[] { MarcoDeCobro.Pago("efectivo", 100m), MarcoDeCobro.Pago("tarjeta", 20m, "APR-9") };
        var eventosAntes = await e.ContarAsync("syn_bandeja_salida");
        var bitacoraAntes = await e.ContarAsync("core_bitacora");
        var movimientosAntes = await e.ContarAsync("inv_movimiento");

        foreach (var paso in PasosQueFallan)
        {
            fallas.Paso = paso;
            fallas.Limpiar();
            var r = await m.VenderAsync(m.Cajero, documento, 100m, pagos.Take(1), clave: "atomica-" + paso);

            Assert.True(r.Estado == HttpStatusCode.InternalServerError, paso + ": " + r.Texto);
            Assert.Contains(paso, fallas.Llamadas.Select(x => x.StartsWith("evento:", StringComparison.Ordinal) ? "evento" : x));
            Assert.True(await e.ContarAsync("ven_documento") == 0, paso);
            Assert.True(await e.ContarAsync("pos_pago") == 0, paso);
            Assert.True(await e.ContarAsync("inv_movimiento") == movimientosAntes, paso);
            Assert.True(await e.ExistenciaAsync(m.Producto, m.T.Almacen) == 50m, paso);
            Assert.True(await e.FolioSiguienteAsync() == 1L, paso);
            Assert.True(await e.ContarAsync("syn_bandeja_salida") == eventosAntes, paso);
            Assert.True(await e.ContarAsync("core_bitacora") == bitacoraAntes, paso);
            Assert.True(await e.ContarAsync("core_idempotencia", "estado_http BETWEEN 200 AND 299 AND ruta LIKE '%/pos/ventas'") == 0, paso);
        }

        fallas.Paso = null;
        var bien = await m.VenderAsync(m.Cajero, documento, 100m, pagos.Take(1), clave: "atomica-final");
        Assert.Equal(HttpStatusCode.Created, bien.Estado);
        Assert.Equal("S1V-000001", bien.Propiedad("folio"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_cobro_criterio_2_repetir_con_la_misma_clave_o_el_mismo_documento_devuelve_la_misma_venta_sin_cobrar_dos_veces_tambien_a_la_vez()
    {
        using var m = await PrepararAsync();
        var e = m.E;
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var documento = EscenarioVentas.NuevoId();
        var pagos = new[] { MarcoDeCobro.Pago("efectivo", 100m) };

        var primera = await m.VenderAsync(m.Cajero, documento, 100m, pagos, clave: "k1");
        Assert.Equal(HttpStatusCode.Created, primera.Estado);
        var mismaClave = await m.VenderAsync(m.Cajero, documento, 100m, pagos, clave: "k1");
        Assert.Equal((HttpStatusCode.Created, primera.Propiedad("folio")), (mismaClave.Estado, mismaClave.Propiedad("folio")));

        // Otra clave con el mismo contenido y los mismos pagos: la misma venta, sin dinero nuevo.
        var otraClave = await m.VenderAsync(m.Cajero, documento, 100m, pagos, clave: "k2");
        Assert.True(otraClave.Estado == HttpStatusCode.Created, otraClave.Texto);
        Assert.Equal(primera.Propiedad("folio"), otraClave.Propiedad("folio"));
        Assert.Equal(primera.Cuerpo.GetProperty("pagos").GetRawText(), otraClave.Cuerpo.GetProperty("pagos").GetRawText());
        Assert.Equal(1, await e.ContarAsync("pos_pago"));
        Assert.Equal(1, await e.ContarAsync("ven_documento"));
        Assert.Equal(49m, await e.ExistenciaAsync(m.Producto, m.T.Almacen));

        // Otro contenido (otra cantidad) con el mismo documento: 409 con el folio. Otros pagos para el mismo documento: 409.
        var otroContenido = await m.VenderAsync(m.Cajero, documento, 200m, [MarcoDeCobro.Pago("efectivo", 200m)], clave: "k3", cantidad: 2m);
        Assert.Equal((HttpStatusCode.Conflict, "ven.documento.ya_confirmado", "S1V-000001"), (otroContenido.Estado, otroContenido.Codigo, otroContenido.Propiedad("folio")));
        var otrosPagos = await m.VenderAsync(m.Cajero, documento, 100m, [MarcoDeCobro.Pago("efectivo", 100m)], clave: "k4");
        Assert.Equal((HttpStatusCode.Conflict, "ven.documento.ya_confirmado"), (otrosPagos.Estado, otrosPagos.Codigo)); // un pagoId nuevo para un documento ya cobrado no es la misma venta
        Assert.Equal(1, await e.ContarAsync("pos_pago"));

        // Un pagoId ya registrado en otra venta: 409 pos.pago.ya_registrado con el documento original.
        var pagoViejo = Guid.Parse(primera.Cuerpo.GetProperty("pagos")[0].GetProperty("pagoId").GetString()!);
        var duplicado = await m.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 100m, id: pagoViejo)], clave: "k5");
        Assert.Equal((HttpStatusCode.Conflict, "pos.pago.ya_registrado", documento), (duplicado.Estado, duplicado.Codigo, duplicado.Propiedad("documentoId")));
        Assert.Equal(1, await e.ContarAsync("ven_documento"));

        // Cinco a la vez, con la misma clave y con claves distintas: una sola venta, un solo cobro, un solo folio.
        var documento2 = EscenarioVentas.NuevoId();
        var pagos2 = new[] { MarcoDeCobro.Pago("efectivo", 100m) };
        var mismaClaveAlaVez = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => m.VenderAsync(m.Cajero, documento2, 100m, pagos2, clave: "carrera-misma")));
        Assert.All(mismaClaveAlaVez, r => Assert.True(r.Estado == HttpStatusCode.Created, r.Texto));
        Assert.Single(mismaClaveAlaVez.Select(r => r.Propiedad("folio")).Distinct());
        var documento3 = EscenarioVentas.NuevoId();
        var pagos3 = new[] { MarcoDeCobro.Pago("efectivo", 100m) };
        var clavesDistintas = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => m.VenderAsync(m.Cajero, documento3, 100m, pagos3, clave: "carrera-" + i)));
        Assert.All(clavesDistintas, r => Assert.True(r.Estado is HttpStatusCode.Created or HttpStatusCode.Conflict, r.Texto));
        Assert.Contains(clavesDistintas, r => r.Estado == HttpStatusCode.Created);
        Assert.Equal(3, await e.ContarAsync("ven_documento"));
        Assert.Equal(3, await e.ContarAsync("pos_pago"));
        Assert.Equal(47m, await e.ExistenciaAsync(m.Producto, m.T.Almacen));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_cobro_criterio_3_dos_cajas_cobran_el_mismo_pendiente_una_cobra_y_la_otra_recibe_el_saldo_y_quien_cobro()
    {
        using var m = await PrepararAsync();
        var e = m.E;
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        await m.TurnoAbiertoAsync(m.Otro, m.Caja2);
        var documento = await m.PendienteAsync(m.Supervisor);
        var movimientos = await e.ContarAsync("inv_movimiento");
        var lista = await e.ObtenerAsync("/api/v1/pos/pendientes-cobro", m.Cajero);
        Assert.Equal((HttpStatusCode.OK, 1), (lista.Estado, lista.Cuerpo.GetProperty("total").GetInt32()));
        Assert.Equal((documento, "ven.documento", 100m, 100m), (lista.Cuerpo.GetProperty("datos")[0].GetProperty("documentoId").GetString(), lista.Cuerpo.GetProperty("datos")[0].GetProperty("documentoTipo").GetString(),
            lista.Cuerpo.GetProperty("datos")[0].GetProperty("total").GetDecimal(), lista.Cuerpo.GetProperty("datos")[0].GetProperty("saldoPorPagar").GetDecimal()));

        // Un cobro menor al saldo es válido y deja el resto pendiente.
        var parcial = await m.CobrarAsync(m.Cajero, documento, [MarcoDeCobro.Pago("efectivo", 60m)]);
        Assert.True(parcial.Estado == HttpStatusCode.Created, parcial.Texto);
        Assert.Equal((60m, 0m, 40m, false), (parcial.Cuerpo.GetProperty("aplicado").GetDecimal(), parcial.Cuerpo.GetProperty("cambio").GetDecimal(), parcial.Cuerpo.GetProperty("saldoPorPagar").GetDecimal(), parcial.Cuerpo.GetProperty("pagado").GetBoolean()));
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/pos/pendientes-cobro", m.Cajero)).Cuerpo.GetProperty("total").GetInt32());

        // La otra caja trae una tarjeta de más: el exceso no puede salir como cambio. Recibe el saldo y quién cobró.
        var excede = await m.CobrarAsync(m.Otro, documento, [MarcoDeCobro.Pago("tarjeta", 100m, "APR-2")]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "pos.cobro.excede_saldo", 40m), (excede.Estado, excede.Codigo, excede.Cuerpo.GetProperty("saldoPorPagar").GetDecimal()));
        var cajeroId = (await e.ObtenerAsync("/api/v1/pos/turnos/actual", m.Cajero)).Cuerpo.GetProperty("cajero").GetProperty("id").GetString();
        Assert.Equal(cajeroId, excede.Cuerpo.GetProperty("cobradoPor").GetProperty("id").GetString());
        Assert.Equal(1, await e.ContarAsync("pos_pago"));

        // Con efectivo, el exceso es cambio.
        var resto = await m.CobrarAsync(m.Otro, documento, [MarcoDeCobro.Pago("efectivo", 100m)]);
        Assert.True(resto.Estado == HttpStatusCode.Created, resto.Texto);
        Assert.Equal((40m, 60m, 0m, true), (resto.Cuerpo.GetProperty("aplicado").GetDecimal(), resto.Cuerpo.GetProperty("cambio").GetDecimal(), resto.Cuerpo.GetProperty("saldoPorPagar").GetDecimal(), resto.Cuerpo.GetProperty("pagado").GetBoolean()));
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/pos/pendientes-cobro", m.Cajero)).Cuerpo.GetProperty("total").GetInt32());
        var sinSaldo = await m.CobrarAsync(m.Cajero, documento, [MarcoDeCobro.Pago("efectivo", 1m)]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.documento.sin_saldo", 0m), (sinSaldo.Estado, sinSaldo.Codigo, sinSaldo.Cuerpo.GetProperty("saldoPorPagar").GetDecimal()));
        Assert.Equal(49m, await e.ExistenciaAsync(m.Producto, m.T.Almacen)); // un cobro no mueve inventario: solo salió la venta del pendiente
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));

        // Dos cajas a la vez por el mismo saldo completo: una cobra, la otra no.
        var otro = await m.PendienteAsync(m.Supervisor);
        var carrera = await Task.WhenAll(m.CobrarAsync(m.Cajero, otro, [MarcoDeCobro.Pago("efectivo", 100m)]), m.CobrarAsync(m.Otro, otro, [MarcoDeCobro.Pago("efectivo", 100m)]));
        Assert.Equal(1, carrera.Count(r => r.Estado == HttpStatusCode.Created));
        var perdedora = carrera.Single(r => r.Estado != HttpStatusCode.Created);
        // Dos desenlaces para quien pierde: sin saldo (con quién cobró) o víctima de un interbloqueo de MySQL (409 reintentable, sin efectos).
        if (perdedora.Estado == HttpStatusCode.Conflict)
        {
            Assert.True(perdedora.Codigo == "core.operacion.reintentable", $"{(int)perdedora.Estado} {perdedora.Texto}");
        }
        else
        {
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.documento.sin_saldo", 0m), (perdedora.Estado, perdedora.Codigo, perdedora.Cuerpo.GetProperty("saldoPorPagar").GetDecimal()));
            Assert.NotNull(perdedora.Cuerpo.GetProperty("cobradoPor").GetProperty("nombre").GetString());
        }

        Assert.Equal(3, await e.ContarAsync("pos_pago"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_POS_51_AC_POS_04_un_total_de_1814_24_pagado_con_2000_en_efectivo_da_185_76_de_cambio()
    {
        using var m = await PrepararAsync();
        var e = m.E;
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var producto = await e.ProductoAsync(m.T, "CP-51", 1814.24m, existencia: 5m);
        var documento = EscenarioVentas.NuevoId();

        var r = await (m with { Producto = producto }).VenderAsync(m.Cajero, documento, 1814.24m, [MarcoDeCobro.Pago("efectivo", 2000.00m)]);

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal((1814.24m, 185.76m, 0m), (r.Cuerpo.GetProperty("total").GetDecimal(), r.Cuerpo.GetProperty("cambio").GetDecimal(), r.Cuerpo.GetProperty("saldoPorPagar").GetDecimal()));
        Assert.Equal(185.76m, r.Cuerpo.GetProperty("pagos")[0].GetProperty("cambio").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("pos_pago", $"pagado_id = UUID_TO_BIN('{documento}') AND forma_pago_id = 'efectivo' AND importe = 2000.00 AND cambio = 185.76"));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND importe_pagado = 1814.24 AND saldo_por_pagar = 0"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_POS_03_AC_POS_04_AC_POS_03_AC_POS_cobro_criterio_4_el_cambio_solo_sale_de_efectivo_y_se_rechaza_forma_inactiva_repetida_o_sin_su_referencia()
    {
        using var m = await PrepararAsync();
        var e = m.E;
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        async Task<RespuestaHttp> Intento(params object[] pagos) => await m.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), 100m, pagos);

        // El cambio sale del efectivo y se asigna a su renglón.
        var conCambio = await Intento(MarcoDeCobro.Pago("efectivo", 150m));
        Assert.True(conCambio.Estado == HttpStatusCode.Created, conCambio.Texto);
        Assert.Equal((150m, 50m, 50m), (conCambio.Cuerpo.GetProperty("pagos")[0].GetProperty("importe").GetDecimal(), conCambio.Cuerpo.GetProperty("pagos")[0].GetProperty("cambio").GetDecimal(), conCambio.Cuerpo.GetProperty("cambio").GetDecimal()));
        Assert.Equal(1, await e.ContarAsync("pos_pago", "forma_pago_id = 'efectivo' AND importe = 150.00 AND cambio = 50.00"));
        var mixto = await Intento(MarcoDeCobro.Pago("tarjeta", 80m, "APR-3"), MarcoDeCobro.Pago("efectivo", 30m));
        Assert.True(mixto.Estado == HttpStatusCode.Created, mixto.Texto);
        Assert.Equal((0m, 30m, 10m), (mixto.Cuerpo.GetProperty("pagos")[0].GetProperty("cambio").GetDecimal(), mixto.Cuerpo.GetProperty("pagos")[1].GetProperty("importe").GetDecimal(), mixto.Cuerpo.GetProperty("pagos")[1].GetProperty("cambio").GetDecimal()));

        // Lo electrónico o «otro» nunca genera cambio.
        Assert.Equal("ven.documento.cambio_mayor_al_efectivo", (await Intento(MarcoDeCobro.Pago("tarjeta", 120m, "APR-4"))).Codigo);
        Assert.Equal("ven.documento.cambio_mayor_al_efectivo", (await Intento(MarcoDeCobro.Pago("vales", 120m))).Codigo);
        Assert.Equal("ven.documento.cambio_mayor_al_efectivo", (await Intento(MarcoDeCobro.Pago("tarjeta", 70m, "APR-5"), MarcoDeCobro.Pago("vales", 50m))).Codigo);

        // Sin su referencia, repetida, desconocida, inactiva, con importe inválido o con un número de tarjeta como referencia.
        var sinReferencia = await Intento(MarcoDeCobro.Pago("tarjeta", 100m));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-POS-002", "pagos[0].referencia"), (sinReferencia.Estado, sinReferencia.Codigo, sinReferencia.Cuerpo.GetProperty("detalle")[0].GetProperty("campo").GetString()));
        Assert.Equal("pos.pago.referencia_no_valida", (await Intento(MarcoDeCobro.Pago("tarjeta", 100m, "4111 1111 1111 1111"))).Codigo);
        Assert.Equal(HttpStatusCode.Created, (await Intento(MarcoDeCobro.Pago("tarjeta", 100m, "4111 1111 1111 1112"))).Estado); // no pasa Luhn: es un folio
        Assert.Equal("core.datos_invalidos", (await Intento(MarcoDeCobro.Pago("efectivo", 50m), MarcoDeCobro.Pago("efectivo", 50m))).Codigo);
        var mismoPago = Guid.CreateVersion7();
        Assert.Equal("core.datos_invalidos", (await Intento(MarcoDeCobro.Pago("efectivo", 50m, id: mismoPago), MarcoDeCobro.Pago("vales", 50m, id: mismoPago))).Codigo);
        Assert.Equal("core.datos_invalidos", (await Intento(MarcoDeCobro.Pago("efectivo", 0m))).Codigo);
        Assert.Equal("core.datos_invalidos", (await Intento(MarcoDeCobro.Pago("efectivo", 10.005m))).Codigo);
        Assert.Equal("pos.pago.forma_no_valida", (await Intento(MarcoDeCobro.Pago("no-existe", 100m))).Codigo);
        var cheque = await e.PublicarAsync("/api/v1/core/catalogos/formas-pago", m.Admin, new { clave = "cheque", descripcion = "Cheque", tipo = "otro" });
        Assert.Equal(HttpStatusCode.Created, cheque.Estado);
        Assert.Equal(HttpStatusCode.Created, (await Intento(MarcoDeCobro.Pago("cheque", 100m))).Estado);
        var baja = await e.ReemplazarAsync($"/api/v1/core/catalogos/formas-pago/{cheque.Propiedad("id")}", m.Admin, new { clave = "cheque", descripcion = "Cheque", tipo = "otro", activo = false, version = 1 });
        Assert.Equal(HttpStatusCode.OK, baja.Estado);
        Assert.Equal("pos.pago.forma_no_valida", (await Intento(MarcoDeCobro.Pago("cheque", 100m))).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync("/api/v1/core/catalogos/formas-pago", m.Admin, new { clave = "raro", descripcion = "Raro", tipo = "cripto" })).Codigo);
        Assert.Equal("core.datos_invalidos", (await Intento()).Codigo); // sin pagos y sin crédito

        // Lo rechazado no dejó nada: solo las ventas que se aceptaron.
        Assert.Equal(4, await e.ContarAsync("ven_documento"));
        Assert.Equal(5, await e.ContarAsync("pos_pago"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_POS_01_AC_POS_01_BR_POS_001_AC_POS_cobro_criterio_5_cobrar_exige_turno_propio_abierto_y_de_esta_caja()
    {
        using var m = await PrepararAsync();
        var e = m.E;
        var pagos = new[] { MarcoDeCobro.Pago("efectivo", 100m) };

        // Sin turno.
        var sinTurno = await m.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), 100m, pagos);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-POS-001"), (sinTurno.Estado, sinTurno.Codigo));
        var pendiente = await m.PendienteAsync(m.Supervisor);
        Assert.Equal("BR-POS-001", (await m.CobrarAsync(m.Cajero, pendiente, pagos)).Codigo);
        Assert.Equal(0, await e.ContarAsync("pos_pago"));

        // El turno de otro no sirve: se cobra con el turno de la sesión.
        var turnoOtro = await m.TurnoAbiertoAsync(m.Otro, m.Caja2);
        Assert.Equal("BR-POS-001", (await m.CobrarAsync(m.Cajero, pendiente, pagos)).Codigo);

        // Turno de una PC con otra caja asignada: no es de esta caja.
        var turno = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        await e.EjecutarAsync($"UPDATE pos_caja SET pc_id = UUID_TO_BIN('{EscenarioDeSesion.DispositivoId}') WHERE id = UUID_TO_BIN('{m.Caja2}')");
        Assert.Equal("pos.caja.no_corresponde_a_la_terminal", (await m.CobrarAsync(m.Cajero, pendiente, pagos)).Codigo);
        await e.EjecutarAsync($"UPDATE pos_caja SET pc_id = NULL WHERE id = UUID_TO_BIN('{m.Caja2}')");
        Assert.Equal(0, await e.ContarAsync("pos_pago"));

        // De un día anterior: se hace el corte antes.
        await e.EjecutarAsync($"UPDATE pos_turno SET abierto_en = DATE_SUB(abierto_en, INTERVAL 2 DAY) WHERE id = UUID_TO_BIN('{turno}')");
        Assert.Equal("pos.turno.de_dia_anterior", (await m.CobrarAsync(m.Cajero, pendiente, pagos)).Codigo);
        await e.EjecutarAsync($"UPDATE pos_turno SET abierto_en = DATE_ADD(abierto_en, INTERVAL 2 DAY) WHERE id = UUID_TO_BIN('{turno}')");

        // Abierto y propio: cobra. Cerrado: no.
        Assert.Equal(HttpStatusCode.Created, (await m.CobrarAsync(m.Cajero, pendiente, pagos)).Estado);
        var corte = await e.CorteAsync(m.Otro, turnoOtro, 1, 0m);
        Assert.Equal(HttpStatusCode.Created, corte.Estado);
        var otroPendiente = await m.PendienteAsync(m.Supervisor);
        Assert.Equal("BR-POS-001", (await m.CobrarAsync(m.Otro, otroPendiente, pagos)).Codigo);
        Assert.Equal(1, await e.ContarAsync("pos_pago"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_cobro_criterio_5_un_cobro_que_llega_mientras_se_cierra_el_turno_entra_completo_en_el_corte_o_no_entra()
    {
        using var m = await PrepararAsync();
        var e = m.E;
        var turno = await m.TurnoAbiertoAsync(m.Supervisor, m.Caja1, 100m);
        var pendientes = new List<string>();
        for (var i = 0; i < 6; i++)
        {
            pendientes.Add(await m.PendienteAsync(m.Supervisor));
        }

        var cobros = pendientes.Select(p => m.CobrarAsync(m.Supervisor, p, [MarcoDeCobro.Pago("efectivo", 100m)])).ToList();
        var corteTarea = e.CorteAsync(m.Supervisor, turno, 1, 100m);
        var resultados = await Task.WhenAll(cobros);
        var corte = await corteTarea;

        Assert.Equal(HttpStatusCode.Created, corte.Estado);
        var aceptados = resultados.Count(r => r.Estado == HttpStatusCode.Created);
        Assert.All(resultados.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.Equal("BR-POS-001", r.Codigo));
        Assert.Equal(100m + (100m * aceptados), corte.Cuerpo.GetProperty("corte").GetProperty("esperado").Importe("efectivo"));
        Assert.Equal(aceptados, await e.ContarAsync("pos_pago"));
        Assert.Equal("BR-POS-001", (await m.CobrarAsync(m.Supervisor, pendientes[0], [MarcoDeCobro.Pago("efectivo", 1m)])).Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_cobro_criterio_6_lo_esperado_del_corte_cuadra_con_un_calculo_independiente_sobre_ventas_cobros_y_cambio_reales()
    {
        using var m = await PrepararAsync();
        var e = m.E;
        var turno = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1, 200m);
        var pendiente = await m.PendienteAsync(m.Cajero);
        var pendienteOtro = await m.PendienteAsync(m.Cajero);
        var motivo = await e.MotivoAsync(m.Admin);

        // Dinero real: venta con cambio, venta mixta, cobro de un pendiente y una salida de efectivo.
        var v1 = await m.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 150m)]);
        var v2 = await m.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 30m), MarcoDeCobro.Pago("tarjeta", 80m, "APR-7")]);
        var c1 = await m.CobrarAsync(m.Cajero, pendiente, [MarcoDeCobro.Pago("efectivo", 100m)]);
        Assert.All(new[] { v1, v2, c1 }, r => Assert.Equal(HttpStatusCode.Created, r.Estado));
        Assert.Equal(HttpStatusCode.Created, (await e.MovimientoAsync(m.Cajero, turno, "salida", 20m, motivo)).Estado);

        // Lo esperado se calcula aparte, con lo que respondió el servidor: fondo + efectivo recibido − cambio − salidas; tarjeta, lo cobrado.
        var respuestas = new[] { v1, v2, c1 }.SelectMany(r => r.Cuerpo.GetProperty("pagos").EnumerateArray()).ToList();
        decimal Neto(string forma) => respuestas.Where(p => p.GetProperty("formaPagoId").GetString() == forma).Sum(p => p.GetProperty("importe").GetDecimal() - p.GetProperty("cambio").GetDecimal());
        var efectivoEsperado = 200m + Neto("efectivo") - 20m;
        var tarjetaEsperada = Neto("tarjeta");
        Assert.Equal((200m + 100m + 20m + 100m - 20m, 80m), (efectivoEsperado, tarjetaEsperada));

        // Con el turno abierto lo esperado no sale para el cajero; el supervisor sí lo ve; el cajero solo ve conteos.
        var actual = await e.ObtenerAsync("/api/v1/pos/turnos/actual", m.Cajero);
        Assert.False(actual.Cuerpo.GetProperty("resumen").TryGetProperty("esperado", out _));
        Assert.Equal((3, 1), (actual.Cuerpo.GetProperty("resumen").GetProperty("cobros").GetInt32() - 1, actual.Cuerpo.GetProperty("resumen").GetProperty("pendientesCapturados").GetInt32()));
        var vista = await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", m.Supervisor);
        Assert.Equal((efectivoEsperado, tarjetaEsperada), (vista.Cuerpo.GetProperty("resumen").GetProperty("esperado").Importe("efectivo"), vista.Cuerpo.GetProperty("resumen").GetProperty("esperado").Importe("tarjeta")));

        // El corte declara lo contado: sin diferencia no hay 428; el pendiente que sigue sin cobrar se advierte y no bloquea.
        var cierre = await e.CorteAsync(m.Cajero, turno, 1, efectivoEsperado, tarjetaEsperada);
        Assert.True(cierre.Estado == HttpStatusCode.Created, cierre.Texto);
        var esperado = cierre.Cuerpo.GetProperty("corte").GetProperty("esperado");
        Assert.Equal((efectivoEsperado, tarjetaEsperada), (esperado.Importe("efectivo"), esperado.Importe("tarjeta")));
        Assert.Equal(0m, cierre.Cuerpo.GetProperty("corte").GetProperty("diferenciaTotal").GetDecimal());
        var advertencia = cierre.Cuerpo.GetProperty("advertencias")[0];
        Assert.Equal(("pos.corte.pendientes_de_cobro", 1), (advertencia.GetProperty("codigo").GetString(), advertencia.GetProperty("cantidad").GetInt32()));
        Assert.NotEqual(pendienteOtro, pendiente);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_POS_52_AC_POS_comprobante_sale_de_las_copias_de_la_venta_y_los_pagos_y_la_reimpresion_queda_en_bitacora()
    {
        using var m = await PrepararAsync();
        var e = m.E;
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var documento = EscenarioVentas.NuevoId();
        Assert.Equal(HttpStatusCode.Created, (await m.VenderAsync(m.Cajero, documento, 100m, [MarcoDeCobro.Pago("efectivo", 120m)])).Estado);
        // El precio del catálogo cambia después: el comprobante sigue con lo vendido (BR-VEN-007).
        await e.EjecutarAsync("UPDATE cat_precio SET importe = 999.00");

        var c = await e.ObtenerAsync($"/api/v1/pos/comprobantes/{documento}", m.Cajero);
        Assert.True(c.Estado == HttpStatusCode.OK, c.Texto);
        Assert.Equal((false, "80", "S1V-000001"), (c.Cuerpo.GetProperty("esCopia").GetBoolean(), c.Propiedad("formato"), c.Cuerpo.GetProperty("documento").GetProperty("folio").GetString()));
        Assert.Equal((100m, 100m, 1m), (c.Cuerpo.GetProperty("documento").GetProperty("total").GetDecimal(), c.Cuerpo.GetProperty("documento").GetProperty("lineas")[0].GetProperty("precioAplicado").GetDecimal(),
            c.Cuerpo.GetProperty("documento").GetProperty("lineas")[0].GetProperty("cantidad").GetDecimal()));
        var pago = c.Cuerpo.GetProperty("pagos")[0];
        Assert.Equal(("efectivo", "Efectivo (valor de prueba)", 120m, 20m), (pago.GetProperty("formaPagoId").GetString(), pago.GetProperty("descripcion").GetString(), pago.GetProperty("importe").GetDecimal(), pago.GetProperty("cambio").GetDecimal()));
        Assert.Equal("C1", c.Cuerpo.GetProperty("caja").GetProperty("clave").GetString());
        Assert.DoesNotContain("costo", c.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "accion = 'pos.comprobante.reimpreso'"));

        var copia = await e.ObtenerAsync($"/api/v1/pos/comprobantes/{documento}?copia=true&formato=58", m.Cajero);
        Assert.Equal((true, "58"), (copia.Cuerpo.GetProperty("esCopia").GetBoolean(), copia.Propiedad("formato")));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "accion = 'pos.comprobante.reimpreso'"));
        Assert.Equal("core.datos_invalidos", (await e.ObtenerAsync($"/api/v1/pos/comprobantes/{documento}?formato=99", m.Cajero)).Codigo);

        // CP-POS-58 (H-06 provisional, DEC-224): el original y la copia llevan la marca. Literal propio de la prueba (contrato, L4).
        Assert.Equal(["DOCUMENTO DE PRUEBA"], c.Cuerpo.GetProperty("leyendas").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(["DOCUMENTO DE PRUEBA"], copia.Cuerpo.GetProperty("leyendas").EnumerateArray().Select(x => x.GetString()));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_VEN_05_AC_VEN_05_BR_VEN_007_renombrar_el_producto_despues_no_cambia_el_nombre_en_la_venta_ni_en_su_reimpresion()
    {
        using var m = await PrepararAsync();
        var e = m.E;
        var muelle = await e.ProductoAsync(m.T, "MUE-3H", 100m, existencia: 5m, nombre: "Muelle delantero 3 hojas");
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var documento = EscenarioVentas.NuevoId();
        var vendida = await (m with { Producto = muelle }).VenderAsync(m.Cajero, documento, 100m, [MarcoDeCobro.Pago("efectivo", 100m)]);
        Assert.True(vendida.Estado == HttpStatusCode.Created, vendida.Texto);

        var concepto = await e.ObtenerAsync($"/api/v1/cat/conceptos/{muelle}", m.T.Admin);
        var cambio = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{muelle}", m.T.Admin, new { nombre = "Muelle renombrado", codigo = "MUE-3H", version = concepto.Cuerpo.GetProperty("version").GetInt32() });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);

        var venta = await e.ObtenerAsync($"/api/v1/ven/documentos/{documento}", m.T.Admin);
        Assert.True(venta.Estado == HttpStatusCode.OK, venta.Texto);
        Assert.Equal("Muelle delantero 3 hojas", venta.Cuerpo.GetProperty("lineas")[0].GetProperty("descripcion").GetString());
        var reimpresion = await e.ObtenerAsync($"/api/v1/pos/comprobantes/{documento}?copia=true", m.Cajero);
        Assert.True(reimpresion.Estado == HttpStatusCode.OK && reimpresion.Cuerpo.GetProperty("esCopia").GetBoolean(), reimpresion.Texto);
        Assert.Equal("Muelle delantero 3 hojas", reimpresion.Cuerpo.GetProperty("documento").GetProperty("lineas")[0].GetProperty("descripcion").GetString());
        Assert.DoesNotContain("Muelle renombrado", reimpresion.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_aislamiento_otra_sucursal_o_empresa_no_ve_documentos_ni_pagos_y_sin_permiso_es_403()
    {
        using var m = await PrepararAsync();
        var e = m.E;
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var documento = EscenarioVentas.NuevoId();
        Assert.Equal(HttpStatusCode.Created, (await m.VenderAsync(m.Cajero, documento, 100m, [MarcoDeCobro.Pago("efectivo", 100m)])).Estado);

        var sinPermiso = await e.ConPermisosAsync("sinpermiso", EscenarioCaja.PermisosDeCajero);
        Assert.Equal(HttpStatusCode.Forbidden, (await m.VenderAsync(sinPermiso, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 100m)])).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await m.CobrarAsync(sinPermiso, documento, [MarcoDeCobro.Pago("efectivo", 1m)])).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/pos/pendientes-cobro", sinPermiso)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/pos/comprobantes/{documento}", sinPermiso)).Estado);

        // Un documento que no existe para esta sucursal responde 404 en cobro y comprobante.
        await m.TurnoAbiertoAsync(m.Otro, m.Caja2);
        var inexistente = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.NotFound, (await m.CobrarAsync(m.Otro, inexistente, [MarcoDeCobro.Pago("efectivo", 1m)])).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/pos/comprobantes/{inexistente}", m.Cajero)).Estado);
        Assert.Equal("pos.cobro.documento_tipo_no_valido", (await e.PublicarAsync("/api/v1/pos/cobros", m.Otro, new { documentoTipo = "xx.otro", documentoId = documento, pagos = new[] { MarcoDeCobro.Pago("efectivo", 1m) } })).Codigo);

        // Dos empresas: documentos de otra sucursal y de otra empresa, y un turno y un pago de la otra empresa, no existen para esta sesión y no se cobran.
        var propios = await e.ContarAsync("pos_pago");
        var cajeroId = (await e.ObtenerAsync("/api/v1/pos/turnos/actual", m.Cajero)).Cuerpo.GetProperty("cajero").GetProperty("id").GetString();
        var ajenos = new List<string>();
        foreach (var (empresa, sucursal) in new[] { (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId), (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId) })
        {
            var id = EscenarioVentas.NuevoId();
            ajenos.Add(id);
            var cliente = EscenarioVentas.NuevoId();
            await e.EjecutarAsync(
                "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) "
                + $"VALUES (UUID_TO_BIN('{cliente}'), UUID_TO_BIN('{empresa}'), 'fisica', 'Cliente ajeno', 'activo', 'cliente ajeno', UTC_TIMESTAMP(3))");
            await e.EjecutarAsync(
                "INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, "
                + "saldo_por_pagar, fecha_local, huella, creado_en) "
                + $"SELECT UUID_TO_BIN('{id}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), 'XXV-', 1, 'XXV-000001', UUID_TO_BIN('{cliente}'), 'Cliente ajeno', id, 'USD', 1, 100, 0, 0, 100, 100, '2026-11-30', REPEAT('a', 64), UTC_TIMESTAMP(3) "
                + "FROM core_usuario LIMIT 1");
        }

        var cajaAjena = Guid.NewGuid();
        var turnoAjeno = Guid.NewGuid();
        var pagoAjeno = Guid.NewGuid();
        var otraEmpresa = $"UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}')";
        await e.EjecutarAsync($"INSERT INTO pos_caja (id, empresa_id, sucursal_id, clave, nombre, creado_en) VALUES (UUID_TO_BIN('{cajaAjena}'), {otraEmpresa}, 'AJ', 'Ajena', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO pos_turno (id, empresa_id, sucursal_id, caja_id, usuario_id, estado, abierto_en, fondo_inicial, creado_en) "
            + $"SELECT UUID_TO_BIN('{turnoAjeno}'), {otraEmpresa}, UUID_TO_BIN('{cajaAjena}'), UUID_TO_BIN('{cajeroId}'), 'cerrado', UTC_TIMESTAMP(3), 0, UTC_TIMESTAMP(3)");
        await e.EjecutarAsync(
            "INSERT INTO pos_pago (id, empresa_id, sucursal_id, turno_id, forma_pago_id, importe, cambio, estado, pagado_tipo, pagado_id, creado_en, creado_por) "
            + $"VALUES (UUID_TO_BIN('{pagoAjeno}'), {otraEmpresa}, UUID_TO_BIN('{turnoAjeno}'), 'efectivo', 100, 0, 'confirmado', 'ven.documento', UUID_TO_BIN('{ajenos[1]}'), UTC_TIMESTAMP(3), UUID_TO_BIN('{cajeroId}'))");
        foreach (var ajeno in ajenos)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await m.CobrarAsync(m.Cajero, ajeno, [MarcoDeCobro.Pago("efectivo", 100m)])).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/pos/comprobantes/{ajeno}", m.Cajero)).Estado);
            var venta = await m.VenderAsync(m.Cajero, ajeno, 100m, [MarcoDeCobro.Pago("efectivo", 100m)]);
            Assert.NotEqual(HttpStatusCode.Created, venta.Estado);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/pos/pagos/{pagoAjeno}", m.Cajero)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/pos/turnos/{turnoAjeno}", m.Supervisor)).Estado);
        Assert.Equal(propios + 1, await e.ContarAsync("pos_pago")); // solo el pago ajeno sembrado a mano: nada se cobró
    }

    [Fact(Timeout = 300_000)]
    public async Task NFR_INT_02_repetir_un_pagoId_con_otro_importe_forma_o_referencia_es_409_en_la_venta_y_en_el_cobro()
    {
        using var m = await PrepararAsync();
        var e = m.E;
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var documento = EscenarioVentas.NuevoId();
        var pagoDeVenta = Guid.CreateVersion7();
        var venta = await m.VenderAsync(m.Cajero, documento, 100m, [MarcoDeCobro.Pago("tarjeta", 100m, "APR-1", pagoDeVenta)], clave: "v-1");
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        var distintos = new[]
        {
            MarcoDeCobro.Pago("tarjeta", 90m, "APR-1", pagoDeVenta),
            MarcoDeCobro.Pago("efectivo", 100m, null, pagoDeVenta),
            MarcoDeCobro.Pago("tarjeta", 100m, "APR-2", pagoDeVenta),
        };
        for (var i = 0; i < distintos.Length; i++)
        {
            var r = await m.VenderAsync(m.Cajero, documento, 100m, [distintos[i]], clave: "v-otro-" + i);
            Assert.Equal((HttpStatusCode.Conflict, "pos.pago.ya_registrado"), (r.Estado, r.Codigo));
        }

        Assert.Equal(1, await e.ContarAsync("pos_pago"));

        var pendiente = await m.PendienteAsync(m.Supervisor);
        var pagoDeCobro = Guid.CreateVersion7();
        var cobro = await m.CobrarAsync(m.Cajero, pendiente, [MarcoDeCobro.Pago("efectivo", 60m, null, pagoDeCobro)], clave: "c-1");
        Assert.True(cobro.Estado == HttpStatusCode.Created, cobro.Texto);
        var variantes = new[]
        {
            MarcoDeCobro.Pago("efectivo", 70m, null, pagoDeCobro),
            MarcoDeCobro.Pago("tarjeta", 60m, "APR-3", pagoDeCobro),
            MarcoDeCobro.Pago("efectivo", 60m, "REF-X", pagoDeCobro),
        };
        for (var i = 0; i < variantes.Length; i++)
        {
            var r = await m.CobrarAsync(m.Cajero, pendiente, [variantes[i]], clave: "c-otro-" + i);
            Assert.Equal((HttpStatusCode.Conflict, "pos.pago.ya_registrado"), (r.Estado, r.Codigo));
        }

        // Un cobro no es una venta: el mismo pagoId con otra clave tampoco cobra dos veces; dice dónde quedó.
        var igual = await m.CobrarAsync(m.Cajero, pendiente, [MarcoDeCobro.Pago("efectivo", 60m, null, pagoDeCobro)], clave: "c-igual");
        Assert.Equal((HttpStatusCode.Conflict, "pos.pago.ya_registrado"), (igual.Estado, igual.Codigo));
        Assert.Equal(2, await e.ContarAsync("pos_pago"));
    }

    [Fact(Timeout = 300_000)]
    public async Task NFR_INT_02_una_venta_a_credito_sin_pagos_repetida_con_otra_clave_es_la_misma_venta_y_no_un_409()
    {
        using var m = await PrepararAsync(conCredito: true);
        var e = m.E;
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var cliente = await e.ClienteAsync(m.T, "Flotilla Ficticia del Valle");
        await e.EjecutarAsync(CreditoDePrueba.Tablas);
        await e.EjecutarAsync($"INSERT INTO prueba_fin_linea (tercero_id, limite, saldo) VALUES (UUID_TO_BIN('{cliente}'), 1000, 0)");
        var documento = EscenarioVentas.NuevoId();
        object Cuerpo() => new { documentoId = documento, clienteId = cliente, lineas = new[] { new { lineaId = Guid.Parse(documento), conceptoId = m.Producto, cantidad = 1m } }, totalEsperado = 100m, aCredito = true };

        var primera = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/ventas", m.Cajero, Cuerpo(), "cred-1");
        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);
        var otraClave = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/ventas", m.Cajero, Cuerpo(), "cred-2");
        Assert.True(otraClave.Estado == HttpStatusCode.Created, otraClave.Texto);
        Assert.Equal(primera.Propiedad("folio"), otraClave.Propiedad("folio"));
        Assert.Equal(1, await e.ContarAsync("ven_documento"));
        Assert.Equal(100m, await e.ConsultarEscalarAsync<decimal>("SELECT saldo FROM prueba_fin_linea"));
        Assert.Equal(0, await e.ContarAsync("pos_pago"));

        // Con dinero de por medio, una repetición sin pagos no lo oculta.
        var pagada = EscenarioVentas.NuevoId();
        Assert.Equal(HttpStatusCode.Created, (await m.VenderAsync(m.Cajero, pagada, 100m, [MarcoDeCobro.Pago("efectivo", 100m)], clave: "p-1")).Estado);
        var sinPagos = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/pos/ventas", m.Cajero, new { documentoId = pagada, lineas = new[] { new { lineaId = Guid.Parse(pagada), conceptoId = m.Producto, cantidad = 1m } }, totalEsperado = 100m, aCredito = true, clienteId = cliente }, "p-2");
        Assert.Equal(HttpStatusCode.Conflict, sinPagos.Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_POS_cobro_criterio_1_si_falla_al_guardar_la_idempotencia_no_queda_venta_ni_pago()
    {
        using var m = await PrepararAsync();
        var e = m.E;
        await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);
        var documento = EscenarioVentas.NuevoId();
        await e.EjecutarAsync("CREATE TRIGGER prueba_falla_idempotencia BEFORE UPDATE ON core_idempotencia FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'falla inyectada'");
        var falla = await m.VenderAsync(m.Cajero, documento, 100m, [MarcoDeCobro.Pago("efectivo", 100m)], clave: "idem-falla");
        await e.EjecutarAsync("DROP TRIGGER prueba_falla_idempotencia");

        Assert.True(falla.Estado == HttpStatusCode.InternalServerError, falla.Texto);
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        Assert.Equal(0, await e.ContarAsync("pos_pago"));
        Assert.Equal(50m, await e.ExistenciaAsync(m.Producto, m.T.Almacen));
        Assert.Equal(1L, await e.FolioSiguienteAsync());
        Assert.Equal(0, await e.ContarAsync("core_idempotencia", "estado_http BETWEEN 200 AND 299 AND ruta LIKE '%/pos/ventas'"));

        var bien = await m.VenderAsync(m.Cajero, documento, 100m, [MarcoDeCobro.Pago("efectivo", 100m)], clave: "idem-falla");
        Assert.Equal(HttpStatusCode.Created, bien.Estado);
    }
}
