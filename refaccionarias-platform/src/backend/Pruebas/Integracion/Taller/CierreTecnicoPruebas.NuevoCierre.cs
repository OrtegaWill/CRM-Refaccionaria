using System.Net;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-539 (OC-18b; SPEC-TAL-004 §6.1 puntos 2 fila 17, 6 y 13.8; DEC-266): nuevo cierre con el documento principal cancelado, cobro complementario y la restricción de TAL para cancelar
/// documentos en VEN, por HTTP. Literales del contrato escritos aquí (L4); datos ficticios.
/// </summary>
public sealed partial class CierreTecnicoPruebas
{
    private sealed record Cancelador(string Cajero, string Gerente, string Motivo);

    /// <summary>Quien cancela documentos en VEN (con su motivo) y quien autoriza la cancelación.</summary>
    private static async Task<Cancelador> CanceladorAsync(EscenarioDeSesion e)
    {
        var motivo = EscenarioTaller.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'CANC-TAL', "
            + "'Motivo ficticio', 'cancelacionVenta', 1, UTC_TIMESTAMP(3))");
        return new Cancelador(
            await e.UsuarioConLimitesAsync("cancela", ["ven.venta.cancelar"]), await e.UsuarioConLimitesAsync("autorizacancela", ["ven.cancelacion.autorizar"]), motivo);
    }

    /// <summary>Cancela el documento como la pantalla de VEN: pide, otro autoriza y se reenvía. Devuelve la última respuesta (la primera, si no pidió autorización).</summary>
    private static async Task<RespuestaHttp> CancelarDocumentoAsync(EscenarioDeSesion e, Cancelador k, string documento)
    {
        var version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM ven_documento WHERE id = UUID_TO_BIN('{documento}')");
        var id = EscenarioTaller.NuevoId();
        object Cuerpo(string? autorizacion) => new { cancelacionId = id, motivoId = k.Motivo, observaciones = "Prueba de taller", autorizacionId = autorizacion, version };
        var pedida = await e.ConClaveAsync(HttpMethod.Post, $"/api/v1/ven/documentos/{documento}/cancelar", k.Cajero, Cuerpo(null), EscenarioTaller.NuevoId());
        if (pedida.Estado != HttpStatusCode.PreconditionRequired)
        {
            return pedida;
        }

        var solicitud = pedida.Propiedad("solicitudId")!;
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", k.Gerente, new { motivo = "Documento con error" })).Estado == HttpStatusCode.OK);
        return await e.ConClaveAsync(HttpMethod.Post, $"/api/v1/ven/documentos/{documento}/cancelar", k.Cajero, Cuerpo(solicitud), EscenarioTaller.NuevoId());
    }

    private static async Task<RespuestaHttp> ComplementarioAsync(
        Cierre c, object[] lineas, decimal total, string? cierreId = null, string? autorizacion = null, string? token = null, int? version = null) =>
        await c.X.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(c.X)}/cobro-complementario", token ?? c.X.Jefe,
            new { cierreId = cierreId ?? EscenarioTaller.NuevoId(), lineas, totalEsperado = total, autorizacionId = autorizacion, version = version ?? await Actividades.VersionAsync(c.X) },
            EscenarioTaller.NuevoId());

    /// <summary>El complementario como la pantalla: 428, el gerente autoriza y se reenvía con el mismo <c>cierreId</c>.</summary>
    private static async Task<RespuestaHttp> ComplementarioAutorizadoAsync(Cierre c, object[] lineas, decimal total, string cierreId)
    {
        var pide = await ComplementarioAsync(c, lineas, total, cierreId);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.Equal("tal.consumo_no_cobrado.autorizar", pide.Propiedad("accion"));
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.True((await c.X.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", c.Gerente, new { motivo = "Se cobra lo que faltó" })).Estado == HttpStatusCode.OK);
        return await ComplementarioAsync(c, lineas, total, cierreId, solicitud);
    }

    private static string Documento(RespuestaHttp r) => r.Cuerpo.GetProperty("documento").GetProperty("id").GetString()!;

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_13_8_fila_17_cancelar_y_volver_a_cerrar_con_varios_anticipos_los_aplica_una_vez_sin_movimientos_y_la_entregada_no_se_cancela()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var caja = await CajaAsync(e, x.T);
        var antiguo = await AnticipoAsync(e, caja, x.M.Cliente, x.Orden, 500m);
        var reciente = await AnticipoAsync(e, caja, x.M.Cliente, x.Orden, 400m);
        var k = await CanceladorAsync(e);

        var primero = EscenarioTaller.NuevoId();
        var cerrada = await CerrarAsync(c, 750m, cierreId: primero);
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        var documento1 = Documento(cerrada);
        var movimientos = await e.ContarAsync("inv_movimiento");

        // Con el documento confirmado, otro cierre es repetición: responde el vigente sin otro documento (AC-TAL-12).
        Assert.Equal(primero, (await CerrarAsync(c, 750m)).Propiedad("cierreId"));
        Assert.Equal(1, await e.ContarAsync("ven_documento"));

        // Se cancela en VEN: los anticipos regresan a su saldo; TAL no se entera hasta el nuevo cierre (la orden sigue lista para entregar).
        var cancelada = await CancelarDocumentoAsync(e, k, documento1);
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);
        var saldos = await SaldosAsync(e, caja, x.M.Cliente, x.Orden);
        Assert.Equal((500m, 400m), (saldos[antiguo], saldos[reciente]));
        Assert.Contains("cobroComplementario", (await e.ObtenerAsync(Orden(x), x.Jefe)).Cuerpo.GetProperty("acciones").EnumerateArray().Select(a => a.GetString()));

        // Versión vieja: 409 sin efecto. Nuevo cierre (filas 17 y 16): otro documento, los anticipos aplicados otra vez del más antiguo y una sola vez, cero movimientos nuevos.
        Assert.Equal("core.version_obsoleta", (await CerrarAsync(c, 750m, version: 1)).Codigo);
        var segundo = EscenarioTaller.NuevoId();
        var nuevo = await CerrarAsync(c, 750m, cierreId: segundo);
        Assert.True(nuevo.Estado == HttpStatusCode.OK, nuevo.Texto);
        var documento2 = Documento(nuevo);
        Assert.NotEqual(documento1, documento2);
        Assert.Equal([(antiguo, 500m), (reciente, 250m)], Aplicados(nuevo));
        Assert.Equal(["tal.cierre.anticipo_por_devolver"], Advertencias(nuevo));
        saldos = await SaldosAsync(e, caja, x.M.Cliente, x.Orden);
        Assert.Equal((0m, 150m), (saldos[antiguo], saldos[reciente]));
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(1, await e.ContarAsync("ven_documento", "estado = 'cancelado'"));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"estado = 'confirmado' AND id = UUID_TO_BIN('{documento2}') AND saldo_por_pagar = 0"));
        Assert.Equal(1, await e.ContarAsync("tal_cierre", $"id = UUID_TO_BIN('{primero}') AND estado = 'reemplazado'"));
        Assert.Equal(1, await e.ContarAsync("tal_cierre", $"id = UUID_TO_BIN('{segundo}') AND estado = 'vigente' AND numero = 2 AND documento_id = UUID_TO_BIN('{documento2}')"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", $"estado = 'lista_entrega' AND documento_venta_id = UUID_TO_BIN('{documento2}')"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{c.Refaccion}') AND cantidad_cobrada = 1"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'cerrar' AND estado_anterior = 'lista_entrega' AND estado_nuevo = 'terminada'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", $"tipo = 'tal.orden.terminada' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.reemplazaA')) = '{primero}'"));

        // Repetir: el nuevo responde lo mismo; el reemplazado, su documento cancelado y nada aplicado (D7). Sin otro documento ni otro evento.
        var repetida = await CerrarAsync(c, 750m);
        Assert.Equal((segundo, documento2), (repetida.Propiedad("cierreId"), Documento(repetida)));
        Assert.Equal([(antiguo, 500m), (reciente, 250m)], Aplicados(repetida));
        var viejo = await CerrarAsync(c, 750m, cierreId: primero);
        Assert.Equal((primero, documento1), (viejo.Propiedad("cierreId"), Documento(viejo)));
        Assert.Empty(Aplicados(viejo));
        Assert.Equal(2, await e.ContarAsync("ven_documento"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.terminada'"));

        // Entregada (OC-19 la escribirá): VEN no cancela su documento, por la restricción de TAL; y otro cierre es repetición.
        await e.EjecutarAsync($"UPDATE tal_orden SET estado = 'entregada', entregada_en = UTC_TIMESTAMP(3) WHERE id = UUID_TO_BIN('{x.Orden}')");
        var bloqueada = await CancelarDocumentoAsync(e, k, documento2);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.documento.cancelacion_bloqueada"), (bloqueada.Estado, bloqueada.Codigo));
        Assert.Contains("La unidad ya se entregó; registra una devolución", bloqueada.Texto, StringComparison.Ordinal);
        Assert.Equal(1, await e.ContarAsync("ven_documento", "estado = 'cancelado'"));
        Assert.Equal(segundo, (await CerrarAsync(c, 750m)).Propiedad("cierreId"));
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_266_complementario_cobra_lo_no_cobrado_uno_vigente_bloquea_cancelar_el_principal_y_el_nuevo_cierre_conserva_lo_clasificado()
    {
        var c = await EnCalidadAsync(cantidadR: 3m, entregar: 3m, devolver: 0m);
        using var e = c.X.E;
        var x = c.X;
        var k = await CanceladorAsync(e);

        // Cierre con 2 × R de cortesía (428 autorizado): cobra 1 × R; cobrada + no cobrada = consumida.
        var cortesia = new[] { new { lineaId = c.Refaccion, cantidad = 2m, clasificacion = "cortesia", motivo = "Cliente frecuente" } };
        var principal = EscenarioTaller.NuevoId();
        var pide = await CerrarAsync(c, 750m, cortesia, principal);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{pide.Propiedad("solicitudId")}/aprobar", c.Gerente, new { motivo = "Cortesía" })).Estado == HttpStatusCode.OK);
        var cerrada = await CerrarAsync(c, 750m, cortesia, principal, pide.Propiedad("solicitudId"));
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        var documento1 = Documento(cerrada);

        // Sin permiso 403; mano de obra, 422; más que consumida − cobrada (3 − 1 = 2), 422; total distinto, 422; nada guardado.
        object R(decimal q) => new { lineaId = c.Refaccion, cantidad = q };
        Assert.Equal(HttpStatusCode.Forbidden, (await ComplementarioAsync(c, [R(1m)], 250m, token: x.Mecanico)).Estado);
        Assert.Equal("core.datos_invalidos", (await ComplementarioAsync(c, [new { lineaId = c.ManoObra, cantidad = 1m }], 500m)).Codigo);
        var excede = await ComplementarioAsync(c, [R(3m)], 750m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.cobro_complementario.excede"), (excede.Estado, excede.Codigo));
        Assert.Equal("ven.calculo.desactualizado", (await ComplementarioAsync(c, [R(1m)], 249m)).Codigo);
        Assert.Equal((1L, 0L), (await e.ContarAsync("tal_cierre"), await e.ContarAsync("ven_documento", "clase = 'complementario'")));

        // Complementario de 1 × R: siempre 428 (DEC-266 (4)); documento complementario surtido por origen, cobrada 2, sin movimientos.
        var movimientos = await e.ContarAsync("inv_movimiento");
        var comp1 = EscenarioTaller.NuevoId();
        var hecho = await ComplementarioAutorizadoAsync(c, [R(1m)], 250m, comp1);
        Assert.True(hecho.Estado == HttpStatusCode.OK, hecho.Texto);
        var documentoC1 = Documento(hecho);
        Assert.Equal(250m, hecho.Cuerpo.GetProperty("documento").GetProperty("total").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documentoC1}') AND clase = 'complementario' AND origen_id = UUID_TO_BIN('{x.Orden}')"));
        Assert.Equal(1, await e.ContarAsync("ven_documento_linea", $"documento_id = UUID_TO_BIN('{documentoC1}') AND surtida_por_origen = 1 AND cantidad = 1 AND costo_unitario = 100"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{c.Refaccion}') AND cantidad_cobrada = 2"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'cobro_complementario'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.cobro_complementario.generado'"));
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));

        // Repetir el mismo cierreId: lo guardado. Otro con complementario vigente: 409. El cierreId del complementario en /cerrar: 409.
        Assert.Equal(documentoC1, Documento(await ComplementarioAsync(c, [R(1m)], 250m, comp1, version: 1)));
        var otro = await ComplementarioAsync(c, [R(1m)], 250m);
        Assert.Equal((HttpStatusCode.Conflict, "tal.cobro_complementario.ya_vigente"), (otro.Estado, otro.Codigo));
        Assert.Equal("tal.cierre.ya_registrado", (await CerrarAsync(c, 750m, cierreId: comp1)).Codigo);

        // El principal no se cancela con el complementario vigente (DEC-266 (3)).
        var bloqueada = await CancelarDocumentoAsync(e, k, documento1);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.documento.cancelacion_bloqueada"), (bloqueada.Estado, bloqueada.Codigo));

        // Complementario equivocado: se cancela y se emite otro, que lo reemplaza; el tope vuelve a 2 y la cobrada queda en la suma de los vigentes (1 + 2).
        Assert.True((await CancelarDocumentoAsync(e, k, documentoC1)).Estado == HttpStatusCode.OK);
        var comp2 = EscenarioTaller.NuevoId();
        var otroHecho = await ComplementarioAutorizadoAsync(c, [R(2m)], 500m, comp2);
        Assert.True(otroHecho.Estado == HttpStatusCode.OK, otroHecho.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_cierre", $"id = UUID_TO_BIN('{comp1}') AND estado = 'reemplazado'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{c.Refaccion}') AND cantidad_cobrada = 3"));

        // Se cancelan complementario y principal y se vuelve a cerrar: lo clasificado del primer cierre sigue sin cobrarse ni pedir autorización (DEC-266 (1)); el complementario queda reemplazado.
        Assert.True((await CancelarDocumentoAsync(e, k, Documento(otroHecho))).Estado == HttpStatusCode.OK);
        Assert.True((await CancelarDocumentoAsync(e, k, documento1)).Estado == HttpStatusCode.OK);
        var condiciones = await CondicionesAsync(c);
        Assert.True(condiciones.Cuerpo.GetProperty("cumple").GetBoolean(), condiciones.Texto);
        var nuevo = await CerrarAsync(c, 750m);
        Assert.True(nuevo.Estado == HttpStatusCode.OK, nuevo.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_cierre", "estado = 'vigente'"));
        Assert.Equal(4, await e.ContarAsync("tal_cierre"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{c.Refaccion}') AND cantidad_cobrada = 1"));
        Assert.Equal(1, await e.ContarAsync("tal_consumo_no_cobrado"));
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));

        // Con el principal cancelado no hay complementario: primero se vuelve a cerrar.
        Assert.True((await CancelarDocumentoAsync(e, k, Documento(nuevo))).Estado == HttpStatusCode.OK);
        Assert.Equal("tal.cobro_complementario.principal_cancelado", (await ComplementarioAsync(c, [R(1m)], 250m)).Codigo);
    }

    /// <summary>Pide la cancelación y la autoriza; devuelve el envío final, listo para lanzarlo cuando la prueba quiera.</summary>
    private static async Task<Func<Task<RespuestaHttp>>> CancelacionAutorizadaAsync(EscenarioDeSesion e, Cancelador k, string documento)
    {
        var version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM ven_documento WHERE id = UUID_TO_BIN('{documento}')");
        var id = EscenarioTaller.NuevoId();
        object Cuerpo(string? autorizacion) => new { cancelacionId = id, motivoId = k.Motivo, observaciones = "Prueba de taller", autorizacionId = autorizacion, version };
        var pedida = await e.ConClaveAsync(HttpMethod.Post, $"/api/v1/ven/documentos/{documento}/cancelar", k.Cajero, Cuerpo(null), EscenarioTaller.NuevoId());
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", k.Gerente, new { motivo = "Documento con error" })).Estado == HttpStatusCode.OK);
        return () => e.ConClaveAsync(HttpMethod.Post, $"/api/v1/ven/documentos/{documento}/cancelar", k.Cajero, Cuerpo(solicitud), EscenarioTaller.NuevoId());
    }

    [Fact(Timeout = 300_000)]
    public async Task DEC_266_3_cancelar_el_principal_y_cobrar_el_complementario_a_la_vez_nunca_deja_el_principal_cancelado_con_un_complementario_vigente()
    {
        var c = await EnCalidadAsync(cantidadR: 3m, entregar: 3m, devolver: 0m);
        using var e = c.X.E;
        var k = await CanceladorAsync(e);
        var cortesia = new[] { new { lineaId = c.Refaccion, cantidad = 2m, clasificacion = "cortesia", motivo = "Cliente frecuente" } };
        var principal = EscenarioTaller.NuevoId();
        var pide = await CerrarAsync(c, 750m, cortesia, principal);
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{pide.Propiedad("solicitudId")}/aprobar", c.Gerente, new { motivo = "Cortesía" })).Estado == HttpStatusCode.OK);
        var documento = Documento(await CerrarAsync(c, 750m, cortesia, principal, pide.Propiedad("solicitudId")));

        // Las dos autorizaciones se obtienen antes, para que solo compitan los envíos finales.
        object[] lineas = [new { lineaId = c.Refaccion, cantidad = 1m }];
        var comp = EscenarioTaller.NuevoId();
        var pideComp = await ComplementarioAsync(c, lineas, 250m, comp);
        Assert.True(pideComp.Estado == HttpStatusCode.PreconditionRequired, pideComp.Texto);
        var solicitud = pideComp.Propiedad("solicitudId")!;
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", c.Gerente, new { motivo = "Se cobra" })).Estado == HttpStatusCode.OK);
        var version = await Actividades.VersionAsync(c.X);
        var cancelar = await CancelacionAutorizadaAsync(e, k, documento);

        // El complementario lee el principal confirmado y se detiene 3 s antes de crear su documento; mientras, VEN cancela el principal. Con la orden compartida en la restricción, la
        // cancelación espera al complementario, lo ve vigente y se rechaza; sin ella, las dos terminan bien y el principal queda cancelado con el complementario vigente.
        c.Falla.PausaAlLeerDocumentoMs = 3000;
        var complementario = ComplementarioAsync(c, lineas, 250m, comp, solicitud, version: version);
        await Task.Delay(500);
        var cancelacion = await cancelar();
        var cobrado = await complementario;
        Assert.True(cobrado.Estado == HttpStatusCode.OK, cobrado.Texto);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.documento.cancelacion_bloqueada"), (cancelacion.Estado, cancelacion.Codigo));
        Assert.Equal(0, await e.ContarAsync("ven_documento", "clase = 'principal' AND estado = 'cancelado'"));
        Assert.Equal(1, await e.ContarAsync("tal_cierre", "clase = 'complementario' AND estado = 'vigente'"));
    }
}
