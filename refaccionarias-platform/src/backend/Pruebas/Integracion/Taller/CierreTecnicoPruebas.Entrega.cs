using System.Net;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-553 (OC-19a; SPEC-TAL-004 §6.1 puntos 7, 8, 10 y 13.6, 13.7, 13.12; AC-TAL-14, AC-TAL-20; BR-TAL-013, BR-TAL-015): pasar a crédito, entregar la unidad y garantías, por HTTP, con el
/// saldo comprobado en VEN. Literales del contrato escritos aquí (L4); datos ficticios.
/// </summary>
public sealed partial class CierreTecnicoPruebas
{
    private sealed record Entregadores(string Asesor, string ConGarantia, string Gerente);

    private static async Task<Entregadores> EntregadoresAsync(EscenarioDeSesion e) => new(
        await e.UsuarioConLimitesAsync("entrega", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.orden.entregar", "tal.importe.consultar"]),
        await e.UsuarioConLimitesAsync("entregagar", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.orden.entregar", "tal.importe.consultar", "tal.garantia.registrar"]),
        await e.UsuarioConLimitesAsync("gerentesaldo", ["tal.entrega.sin_pago.autorizar"]));

    private static async Task<RespuestaHttp> EntregarAsync(
        Cierre c, string token, decimal? lectura = null, string? motivo = "Firmó en papel; se digitaliza después", object[]? garantias = null, string? autorizacion = null,
        string? entregaId = null, int? version = null, string? clave = null, Guid? archivo = null) =>
        await c.X.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(c.X)}/entregar", token,
            new
            {
                entregaId = entregaId ?? EscenarioTaller.NuevoId(),
                lecturaUsoSalida = lectura,
                recibioNombre = "Persona Ficticia Recibe",
                aceptacionArchivoId = archivo,
                sinAceptacionMotivo = motivo,
                garantias = garantias ?? [],
                autorizacionId = autorizacion,
                version = version ?? await Actividades.VersionAsync(c.X),
            },
            clave ?? EscenarioTaller.NuevoId());

    private static async Task<RespuestaHttp> PasarACreditoAsync(Cierre c, string token, int? version = null) =>
        await c.X.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(c.X)}/pasar-a-credito", token, new { version = version ?? await Actividades.VersionAsync(c.X) }, EscenarioTaller.NuevoId());

    /// <summary>Cierra por 750.00 (sin anticipos, el saldo queda en 750.00). Devuelve el documento.</summary>
    private static async Task<string> CerradaAsync(Cierre c)
    {
        var cerrada = await CerrarAsync(c, 750m);
        Assert.True(cerrada.Estado == HttpStatusCode.OK, cerrada.Texto);
        return Documento(cerrada);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_14_BR_TAL_013_entregar_con_saldo_pide_autorizacion_valida_lectura_y_aceptacion_y_la_unidad_se_entrega_una_vez()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var quien = await EntregadoresAsync(e);
        var documento = await CerradaAsync(c);
        var acciones = (await e.ObtenerAsync(Orden(x), quien.Asesor)).Cuerpo.GetProperty("acciones").EnumerateArray().Select(a => a.GetString()).ToList();
        Assert.Contains("entregar", acciones);
        Assert.Contains("pasarACredito", acciones);
        await e.EjecutarAsync($"UPDATE tal_recepcion SET lectura_uso = 1000 WHERE orden_id = UUID_TO_BIN('{x.Orden}')");
        var movimientos = await e.ContarAsync("inv_movimiento");

        // Lo previo para la pantalla: estado y saldo del documento (VEN), condición prevista, lectura de ingreso, garantías propuestas (vacías) y líneas que las admiten.
        // Sin tal.importe.consultar no viajan el saldo ni los importes del documento.
        var previo = await e.ObtenerAsync($"{Orden(x)}/entrega", quien.Asesor);
        Assert.True(previo.Estado == HttpStatusCode.OK, previo.Texto);
        Assert.Equal(("conSaldo", 750m, 1000m), (previo.Propiedad("condicionPago"), previo.Cuerpo.GetProperty("saldo").GetDecimal(), previo.Cuerpo.GetProperty("lecturaIngreso").GetDecimal()));
        var doc = previo.Cuerpo.GetProperty("documentos").EnumerateArray().Single();
        Assert.Equal((documento, "principal", "confirmado", 750m), (doc.GetProperty("id").GetString(), doc.GetProperty("clase").GetString(), doc.GetProperty("estado").GetString(),
            doc.GetProperty("saldoPorPagar").GetDecimal()));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, previo.Cuerpo.GetProperty("manoObra").GetProperty("dias").ValueKind);
        Assert.Equal(
            new[] { c.ManoObra, c.Refaccion }.Order(StringComparer.Ordinal),
            previo.Cuerpo.GetProperty("lineasConGarantia").EnumerateArray().Select(l => l.GetString()!).Order(StringComparer.Ordinal));
        var consultor = await e.UsuarioConLimitesAsync("consultor", ["tal.orden.consultar", "tal.orden.consultar_todas"]);
        var sinImportes = await e.ObtenerAsync($"{Orden(x)}/entrega", consultor);
        Assert.True(sinImportes.Estado == HttpStatusCode.OK, sinImportes.Texto);
        Assert.False(sinImportes.Cuerpo.TryGetProperty("saldo", out _));
        Assert.DoesNotContain("saldoPorPagar", sinImportes.Texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/tal/ordenes/{EscenarioTaller.NuevoId()}/entrega", quien.Asesor)).Estado);

        // Sin permiso, 403; sin aceptación ni motivo, 422; sin lectura o menor que la de ingreso, 422; versión vieja, 409. Nada cambia.
        Assert.Equal(HttpStatusCode.Forbidden, (await EntregarAsync(c, x.Mecanico, 1500m)).Estado);
        Assert.Equal("tal.entrega.aceptacion_requerida", (await EntregarAsync(c, quien.Asesor, 1500m, motivo: null)).Codigo);
        var sinLectura = await EntregarAsync(c, quien.Asesor);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (sinLectura.Estado, sinLectura.Codigo));
        var menor = await EntregarAsync(c, quien.Asesor, 999m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.entrega.lectura_menor"), (menor.Estado, menor.Codigo));
        Assert.Equal(1000m, menor.Cuerpo.GetProperty("lecturaIngreso").GetDecimal());
        Assert.Equal(HttpStatusCode.Conflict, (await EntregarAsync(c, quien.Asesor, 1500m, version: 1)).Estado);

        // Con saldo: 428 por el saldo (N3, DEC-265); el gerente autoriza y se reenvía con el mismo entregaId.
        var entregaId = EscenarioTaller.NuevoId();
        var pide = await EntregarAsync(c, quien.Asesor, 1500m, entregaId: entregaId);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.Equal("tal.entrega.sin_pago.autorizar", pide.Propiedad("accion"));
        Assert.Equal(0, await e.ContarAsync("tal_entrega"));
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", quien.Gerente, new { motivo = "Cliente de confianza" })).Estado == HttpStatusCode.OK);
        var clave = EscenarioTaller.NuevoId();
        var versionAntes = await Actividades.VersionAsync(x);
        var entregada = await EntregarAsync(c, quien.Asesor, 1500m, autorizacion: solicitud, entregaId: entregaId, version: versionAntes, clave: clave);
        Assert.True(entregada.Estado == HttpStatusCode.OK, entregada.Texto);
        Assert.Equal((entregaId, "entregada", "conSaldo", 750m), (entregada.Propiedad("entregaId"), entregada.Propiedad("estado"), entregada.Propiedad("condicionPago"),
            entregada.Cuerpo.GetProperty("saldoAlEntregar").GetDecimal()));
        Assert.Equal(1, await e.ContarAsync("tal_entrega", $"id = UUID_TO_BIN('{entregaId}') AND condicion_pago = 'con_saldo' AND saldo_al_entregar = 750 AND autorizacion_saldo_id = UUID_TO_BIN('{solicitud}')"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{x.Orden}') AND estado = 'entregada' AND entregada_en IS NOT NULL AND pagada_en IS NULL"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'entregar' AND estado_anterior = 'lista_entrega' AND estado_nuevo = 'entregada'"));
        Assert.Equal(1, await e.ContarAsync("ter_unidad", $"id = UUID_TO_BIN('{x.M.Unidad}') AND lectura_uso = 1500"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.entregada' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.entrega.condicionPago')) = 'conSaldo'"));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND estado = 'confirmado' AND saldo_por_pagar = 750 AND a_credito = 0"));
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));

        // La misma clave repite el 200; otra entrega es 409 con la primera; ningún evento más.
        Assert.Equal(entregaId, (await EntregarAsync(c, quien.Asesor, 1500m, autorizacion: solicitud, entregaId: entregaId, version: versionAntes, clave: clave)).Propiedad("entregaId"));
        var segunda = await EntregarAsync(c, quien.Asesor, 1600m);
        Assert.Equal((HttpStatusCode.Conflict, "tal.entrega.ya_registrada"), (segunda.Estado, segunda.Codigo));
        Assert.Equal(entregaId, segunda.Cuerpo.GetProperty("entrega").GetProperty("entregaId").GetString());
        Assert.Equal(1, await e.ContarAsync("tal_entrega"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.entregada'"));

        // Entregada: VEN no cancela su documento (corresponde una devolución) y ya no se pasa a crédito.
        var k = await CanceladorAsync(e);
        Assert.Equal("ven.documento.cancelacion_bloqueada", (await CancelarDocumentoAsync(e, k, documento)).Codigo);
        Assert.Equal("tal.orden.estado_no_admitido", (await PasarACreditoAsync(c, quien.Asesor)).Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_20_BR_TAL_015_pagada_con_anticipo_entrega_con_garantias_por_dias_y_uso_y_cambiar_lo_propuesto_pide_permiso()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var quien = await EntregadoresAsync(e);
        var caja = await CajaAsync(e, x.T);
        _ = await AnticipoAsync(e, caja, x.M.Cliente, x.Orden, 750m);
        _ = await CerradaAsync(c);
        await e.ParametroAsync(x.T.Admin, "tal.garantia_mano_obra_dias", "empresa", "30");
        var previo = await e.ObtenerAsync($"{Orden(x)}/entrega", quien.Asesor);
        Assert.Equal(("pagado", 30), (previo.Propiedad("condicionPago"), previo.Cuerpo.GetProperty("manoObra").GetProperty("dias").GetInt32()));
        object Mo(int dias) => new { lineaId = c.ManoObra, dias };
        object Refaccion() => new { lineaId = c.Refaccion, dias = 90, uso = 5000m, condiciones = "No cubre mal uso" };

        // Una línea que no es de la orden, 422; garantía por uso sin lectura, 422; la refacción no tiene nada propuesto: sin tal.garantia.registrar, 403.
        Assert.Equal("core.datos_invalidos", (await EntregarAsync(c, quien.Asesor, 1500m, garantias: [new { lineaId = EscenarioTaller.NuevoId(), dias = 30 }])).Codigo);
        Assert.Equal("core.datos_invalidos", (await EntregarAsync(c, quien.Asesor, garantias: [Refaccion()])).Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, (await EntregarAsync(c, quien.Asesor, 1500m, garantias: [Mo(30), Refaccion()])).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await EntregarAsync(c, quien.Asesor, 1500m, garantias: [Mo(31)])).Estado);
        Assert.Equal(0, await e.ContarAsync("tal_garantia"));

        // Con el permiso: pagada (el anticipo cubrió todo), sin 428; mano de obra 30 días (el día final cuenta) y refacción 90 días o 5000 de uso desde la lectura de salida.
        var entregada = await EntregarAsync(c, quien.ConGarantia, 1500m, garantias: [Mo(30), Refaccion()]);
        Assert.True(entregada.Estado == HttpStatusCode.OK, entregada.Texto);
        Assert.Equal(("pagado", 0m), (entregada.Propiedad("condicionPago"), entregada.Cuerpo.GetProperty("saldoAlEntregar").GetDecimal()));
        var garantias = entregada.Cuerpo.GetProperty("garantias").EnumerateArray().ToDictionary(g => g.GetProperty("lineaId").GetString()!);
        var mo = garantias[c.ManoObra];
        var desde = DateOnly.Parse(mo.GetProperty("desde").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(("manoObra", desde.AddDays(30)), (mo.GetProperty("tipo").GetString(), DateOnly.Parse(mo.GetProperty("vigenteHastaFecha").GetString()!, System.Globalization.CultureInfo.InvariantCulture)));
        Assert.False(mo.TryGetProperty("vigenteHastaUso", out _));
        var r = garantias[c.Refaccion];
        Assert.Equal((desde.AddDays(90), 6500m), (DateOnly.Parse(r.GetProperty("vigenteHastaFecha").GetString()!, System.Globalization.CultureInfo.InvariantCulture), r.GetProperty("vigenteHastaUso").GetDecimal()));
        Assert.Equal(1, await e.ContarAsync("tal_garantia", $"orden_linea_id = UUID_TO_BIN('{c.ManoObra}') AND tipo = 'mano_obra' AND DATEDIFF(vigente_hasta_fecha, desde) = 30 AND vigente_hasta_uso IS NULL"));
        Assert.Equal(1, await e.ContarAsync("tal_garantia", $"orden_linea_id = UUID_TO_BIN('{c.Refaccion}') AND uso_inicial = 1500 AND vigente_hasta_uso = 6500 AND condiciones = 'No cubre mal uso'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{x.Orden}') AND estado = 'entregada' AND pagada_en IS NOT NULL"));
        Assert.Equal(1, await e.ContarAsync("tal_entrega", "condicion_pago = 'pagado' AND saldo_al_entregar = 0 AND autorizacion_saldo_id IS NULL AND sin_aceptacion_motivo IS NOT NULL"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.garantia.otorgada'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_13_6_pasar_a_credito_todo_el_saldo_y_entregar_a_credito()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var quien = await EntregadoresAsync(e);
        _ = await e.LineaOkAsync(await e.UsuarioConLimitesAsync("adminfin", ["fin.credito.administrar"]), x.M.Cliente, 5000m, 30);
        var documento = await CerradaAsync(c);

        Assert.Equal(HttpStatusCode.Forbidden, (await PasarACreditoAsync(c, x.Mecanico)).Estado);
        Assert.Equal(HttpStatusCode.Conflict, (await PasarACreditoAsync(c, quien.Asesor, version: 1)).Estado);
        var antes = await Actividades.VersionAsync(x);
        var credito = await PasarACreditoAsync(c, quien.Asesor);
        Assert.True(credito.Estado == HttpStatusCode.OK, credito.Texto);
        Assert.Equal((documento, 750m, 0m, antes + 1), (credito.Propiedad("documentoId"), credito.Cuerpo.GetProperty("importeACredito").GetDecimal(),
            credito.Cuerpo.GetProperty("saldoPorPagar").GetDecimal(), credito.Cuerpo.GetProperty("version").GetInt32()));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND a_credito = 1 AND saldo_por_pagar = 0"));
        Assert.Equal(1, await e.ContarAsync("fin_documento_cobrar", $"documento_venta_id = UUID_TO_BIN('{documento}')"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'pasar_a_credito'"));
        Assert.Equal("ven.documento.sin_saldo", (await PasarACreditoAsync(c, quien.Asesor)).Codigo);

        var entregada = await EntregarAsync(c, quien.Asesor);
        Assert.True(entregada.Estado == HttpStatusCode.OK, entregada.Texto);
        Assert.Equal("credito", entregada.Propiedad("condicionPago"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", $"id = UUID_TO_BIN('{x.Orden}') AND estado = 'entregada' AND pagada_en IS NOT NULL"));

        // IT-573: sin firma, la relectura trae el motivo y no el archivo; sin lectura de ingreso, la de salida es nula.
        var guardada = (await e.ObtenerAsync($"{Orden(x)}/entrega", quien.Asesor)).Cuerpo.GetProperty("entrega");
        Assert.Equal(("credito", "Firmó en papel; se digitaliza después", 0m), (guardada.GetProperty("condicionPago").GetString(), guardada.GetProperty("sinAceptacionMotivo").GetString(),
            guardada.GetProperty("saldoAlEntregar").GetDecimal()));
        Assert.False(guardada.TryGetProperty("aceptacionArchivoId", out _));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, guardada.GetProperty("lecturaUsoSalida").ValueKind);
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_13_7_cancelar_el_documento_contra_entregar_en_los_dos_ordenes_nunca_deja_entregada_con_documento_cancelado()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var quien = await EntregadoresAsync(e);
        var caja = await CajaAsync(e, x.T);
        _ = await AnticipoAsync(e, caja, x.M.Cliente, x.Orden, 750m);
        var k = await CanceladorAsync(e);

        // Cancela primero: la entrega lee el documento cancelado y se rechaza; primero se vuelve a cerrar.
        var documento1 = await CerradaAsync(c);
        Assert.True((await CancelarDocumentoAsync(e, k, documento1)).Estado == HttpStatusCode.OK);
        var rechazada = await EntregarAsync(c, quien.Asesor);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.entrega.documento_cancelado"), (rechazada.Estado, rechazada.Codigo));
        var documento2 = await CerradaAsync(c);
        Assert.NotEqual(documento1, documento2);

        // Entrega primero: lee el documento con la orden bloqueada y se detiene 3 s antes de registrar; mientras, VEN cancela. La restricción de TAL espera la orden, la ve entregada y
        // rechaza. Si la entrega leyera el documento antes de bloquear la orden, la cancelación terminaría y quedaría entregada con el documento cancelado.
        var cancelar = await CancelacionAutorizadaAsync(e, k, documento2);
        var version = await Actividades.VersionAsync(x);
        c.Falla.PausaAlConsultarSaldosMs = 3000;
        var entrega = EntregarAsync(c, quien.Asesor, version: version);
        await Task.Delay(500);
        var cancelacion = await cancelar();
        var entregada = await entrega;
        Assert.True(entregada.Estado == HttpStatusCode.OK, entregada.Texto);
        Assert.Equal("pagado", entregada.Propiedad("condicionPago"));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.documento.cancelacion_bloqueada"), (cancelacion.Estado, cancelacion.Codigo));
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento2}') AND estado = 'confirmado'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_004_8_pasar_a_credito_mientras_se_entrega_espera_la_orden_y_no_pasa_a_credito_lo_entregado_con_saldo()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var quien = await EntregadoresAsync(e);
        _ = await e.LineaOkAsync(await e.UsuarioConLimitesAsync("adminfin", ["fin.credito.administrar"]), x.M.Cliente, 5000m, 30);
        var documento = await CerradaAsync(c);
        var entregaId = EscenarioTaller.NuevoId();
        var pide = await EntregarAsync(c, quien.Asesor, entregaId: entregaId);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", quien.Gerente, new { motivo = "Cliente de confianza" })).Estado == HttpStatusCode.OK);

        // La entrega con saldo autorizado se detiene 3 s con la orden bloqueada; el crédito pedido con la misma versión espera la orden y, al seguir, la versión ya cambió.
        // Sin el bloqueo de la orden en el crédito, VEN pasaría el saldo a crédito mientras la entrega lo registra como saldo pendiente.
        var version = await Actividades.VersionAsync(x);
        c.Falla.PausaAlConsultarSaldosMs = 3000;
        var entrega = EntregarAsync(c, quien.Asesor, autorizacion: solicitud, entregaId: entregaId, version: version);
        await Task.Delay(500);
        var credito = await PasarACreditoAsync(c, quien.Asesor, version);
        var entregada = await entrega;
        Assert.True(entregada.Estado == HttpStatusCode.OK, entregada.Texto);
        Assert.Equal("conSaldo", entregada.Propiedad("condicionPago"));
        Assert.Equal(HttpStatusCode.Conflict, credito.Estado);
        Assert.Equal(1, await e.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{documento}') AND a_credito = 0 AND saldo_por_pagar = 750"));
        Assert.Equal(0, await e.ContarAsync("fin_documento_cobrar", $"documento_venta_id = UUID_TO_BIN('{documento}')"));
    }
}
