using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Taller.Aplicacion;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-554 (OC-19b; SPEC-TAL-004 §6.1 puntos 8, 9, 10 y 13.11, 13.12; AC-TAL-20; BR-INV-001): reingreso de piezas después del cierre con tope y por compensación, garantías con su vigencia
/// calculada al consultar y comprobante de entrega, por HTTP. Literales del contrato escritos aquí (L4); datos ficticios.
/// </summary>
public sealed partial class CierreTecnicoPruebas
{
    private static async Task<string> EntregaOriginalAsync(Cierre c) =>
        await c.X.E.ConsultarEscalarAsync<string>(
            $"SELECT BIN_TO_UUID(id) FROM tal_entrega_refaccion WHERE orden_linea_id = UUID_TO_BIN('{c.Refaccion}') AND sentido = 'entrega' ORDER BY creado_en LIMIT 1");

    private static async Task<RespuestaHttp> ReingresarAsync(
        Cierre c, string token, decimal cantidad = 1m, string? reingresoId = null, int? version = null, string? clave = null, string? original = null) =>
        await c.X.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(c.X)}/reingresos", token,
            new
            {
                reingresoId = reingresoId ?? EscenarioTaller.NuevoId(),
                lineaId = c.Refaccion,
                entregaOriginalId = original ?? await EntregaOriginalAsync(c),
                cantidad,
                condicion = "vendible",
                motivo = "sobrante",
                nota = "Apareció en la bahía",
                version = version ?? await Actividades.VersionAsync(c.X),
            },
            clave ?? EscenarioTaller.NuevoId());

    /// <summary>Lo que deja VEN al registrar una devolución de la línea del documento (su flujo lo prueba VEN): <c>cantidad_devuelta</c> de la línea de R.</summary>
    private static Task DevueltaEnVentasAsync(Cierre c, decimal cantidad) =>
        c.X.E.EjecutarAsync(
            $"UPDATE ven_documento_linea SET cantidad_devuelta = {cantidad.ToString(System.Globalization.CultureInfo.InvariantCulture)} "
            + $"WHERE id = (SELECT documento_linea_id FROM tal_cierre_linea WHERE orden_linea_id = UUID_TO_BIN('{c.Refaccion}'))");

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_13_11_BR_INV_001_reingreso_despues_del_cierre_solo_con_devolucion_en_ventas_y_una_vez()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        _ = await CerradaAsync(c);
        Assert.Contains("reingresar", (await e.ObtenerAsync(Orden(x), x.Jefe)).Cuerpo.GetProperty("acciones").EnumerateArray().Select(a => a.GetString()));
        var movimientos = await e.ContarAsync("inv_movimiento");

        // Consumida 1 y cobrada 1: sin devolución en VEN no entra (tope 0). Sin permiso, 403; versión vieja, 409. Nada se mueve.
        var sinDevolucion = await ReingresarAsync(c, x.Jefe);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.reingreso.sin_devolucion"), (sinDevolucion.Estado, sinDevolucion.Codigo));
        Assert.Equal(0m, sinDevolucion.Cuerpo.GetProperty("maximo").GetDecimal());
        Assert.Equal(HttpStatusCode.Forbidden, (await ReingresarAsync(c, x.Mecanico)).Estado);
        Assert.Equal("core.version_obsoleta", (await ReingresarAsync(c, x.Jefe, version: 1)).Codigo);
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));

        // VEN devolvió 1: entra una vez, compensando la salida original; la consumida baja, la cobrada no cambia.
        await DevueltaEnVentasAsync(c, 1m);
        var versionAntes = await Actividades.VersionAsync(x);
        var id = EscenarioTaller.NuevoId();
        var clave = EscenarioTaller.NuevoId();
        var reingreso = await ReingresarAsync(c, x.Jefe, reingresoId: id, version: versionAntes, clave: clave);
        Assert.True(reingreso.Estado == HttpStatusCode.Created, reingreso.Texto);
        Assert.Equal((0m, 1m, 1m, 0m, "listaEntrega", versionAntes + 1), (reingreso.Cuerpo.GetProperty("consumida").GetDecimal(), reingreso.Cuerpo.GetProperty("cobrada").GetDecimal(),
            reingreso.Cuerpo.GetProperty("devuelta").GetDecimal(), reingreso.Cuerpo.GetProperty("reingresable").GetDecimal(), reingreso.Propiedad("estadoOrden"),
            reingreso.Cuerpo.GetProperty("version").GetInt32()));
        Assert.Equal(movimientos + 1, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(1, await e.ContarAsync("tal_entrega_refaccion", $"id = UUID_TO_BIN('{id}') AND sentido = 'devolucion' AND reponer = 0 AND movimiento_id IS NOT NULL"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{c.Refaccion}') AND cantidad_consumida = 0 AND cantidad_cobrada = 1"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'pieza_reingresada'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.refaccion.devuelta' AND JSON_EXTRACT(cuerpo, '$.reingreso') = true"));

        // La misma clave repite el 201; el mismo reingresoId con otra clave, 409; otro reingreso de esa entrega ya no cabe (BR-TAL-009). Nada se mueve dos veces.
        Assert.Equal(HttpStatusCode.Created, (await ReingresarAsync(c, x.Jefe, reingresoId: id, version: versionAntes, clave: clave)).Estado);
        var repetido = await ReingresarAsync(c, x.Jefe, reingresoId: id);
        Assert.Equal((HttpStatusCode.Conflict, "tal.entrega_refaccion.ya_registrada"), (repetido.Estado, repetido.Codigo));
        Assert.Equal("BR-TAL-009", (await ReingresarAsync(c, x.Jefe)).Codigo);
        Assert.Equal(movimientos + 1, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.refaccion.devuelta' AND JSON_EXTRACT(cuerpo, '$.reingreso') = true"));
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_13_11_BR_INV_001_pieza_clasificada_de_una_orden_cancelada_entra_una_vez_y_la_segunda_se_rechaza()
    {
        // §14.3: la pieza entregada ya se abrió (cargo interno, con autorización), nadie comenzó el trabajo y la orden se cancela (paso 10).
        var c = await EnCalidadAsync(cantidadR: 1m, entregar: 1m, devolver: 0m, trabajar: false);
        using var e = c.X.E;
        var x = c.X;
        var consumos = new[] { new { lineaId = c.Refaccion, cantidad = 1m, clasificacion = "cargoInterno", motivo = "Se abrió y no puede volver" } };
        var pide = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/clasificar-consumo", x.Jefe, new { consumos, version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        var solicitud = pide.Propiedad("solicitudId");
        Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", c.Gerente, new { motivo = "Revisado" })).Estado == HttpStatusCode.OK);
        var clasificada = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/clasificar-consumo", x.Jefe, new { consumos, autorizacionId = solicitud, version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(clasificada.Estado == HttpStatusCode.OK, clasificada.Texto);
        var cancelada = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/cancelar", x.Jefe, new { motivo = "El cliente desiste", version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);
        Assert.Equal("cancelada", cancelada.Propiedad("estado"));

        // La pieza aparece: entra una vez, sin documento en VEN.
        var movimientos = await e.ContarAsync("inv_movimiento");
        var original = await EntregaOriginalAsync(c);
        var reingreso = await ReingresarAsync(c, x.Jefe, original: original);
        Assert.True(reingreso.Estado == HttpStatusCode.Created, reingreso.Texto);
        Assert.Equal("cancelada", reingreso.Propiedad("estadoOrden"));
        Assert.Equal(movimientos + 1, await e.ContarAsync("inv_movimiento"));

        // La segunda se rechaza y no mueve nada (BR-TAL-009).
        var segunda = await ReingresarAsync(c, x.Jefe, original: original);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-009"), (segunda.Estado, segunda.Codigo));
        Assert.Equal(movimientos + 1, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(1, await e.ContarAsync("tal_entrega_refaccion", "sentido = 'devolucion'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{c.Refaccion}') AND cantidad_consumida = 0 AND cantidad_cobrada = 0"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_004_9_reingresos_a_la_vez_un_solo_ganador_y_fuera_de_estado_409()
    {
        var c = await EnCalidadAsync(entregar: 2m, devolver: 0m);
        using var e = c.X.E;
        var x = c.X;

        // En control de calidad todavía no es reingreso (es devolución): 409.
        Assert.Equal("tal.orden.estado_no_admitido", (await ReingresarAsync(c, x.Jefe)).Codigo);

        // Consumida 2 y cobrada 2; VEN devolvió 1: cinco reingresos de 1 a la vez con la misma versión. Uno gana; la orden bloqueada serializa a los demás.
        Assert.Equal(HttpStatusCode.OK, (await CerrarAsync(c, 1000m)).Estado);
        await DevueltaEnVentasAsync(c, 1m);
        var movimientos = await e.ContarAsync("inv_movimiento");
        var version = await Actividades.VersionAsync(x);
        var original = await EntregaOriginalAsync(c);
        var respuestas = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => ReingresarAsync(c, x.Jefe, version: version, original: original)));
        Assert.Single(respuestas, r => r.Estado == HttpStatusCode.Created);
        Assert.All(respuestas.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.Estado));
        Assert.Equal(movimientos + 1, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{c.Refaccion}') AND cantidad_consumida = 1 AND cantidad_cobrada = 2"));

        // Con la versión nueva, lo que queda no alcanza: devuelta 1 + consumida 1 − cobrada 2 = 0.
        var otro = await ReingresarAsync(c, x.Jefe, original: original);
        Assert.Equal(("tal.reingreso.sin_devolucion", 0m), (otro.Codigo, otro.Cuerpo.GetProperty("maximo").GetDecimal()));

        // Sin entrega no hay comprobante de entrega: 409.
        var sinEntrega = await e.ObtenerAsync($"{Orden(x)}/entrega/pdf", x.Jefe);
        Assert.Equal((HttpStatusCode.Conflict, "tal.orden.estado_no_admitido"), (sinEntrega.Estado, sinEntrega.Codigo));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_20_garantias_activas_por_fecha_local_y_por_uso_y_comprobante_de_entrega_sin_precios()
    {
        var c = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var quien = await EntregadoresAsync(e);

        // Zona UTC+14: con el reloj de la prueba (12:00 UTC) la fecha local es la del día siguiente a la UTC.
        const string zonaDePrueba = "Etc/GMT-14";
        await e.EjecutarAsync($"UPDATE core_sucursal SET zona_horaria = '{zonaDePrueba}'");
        await e.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = '{zonaDePrueba}'");
        await e.EjecutarAsync($"UPDATE tal_recepcion SET lectura_uso = 1000 WHERE orden_id = UUID_TO_BIN('{x.Orden}')");
        _ = await CerradaAsync(c);
        await e.ParametroAsync(x.T.Admin, "tal.garantia_mano_obra_dias", "empresa", "30");
        var entregada = await EntregarAsync(
            c, quien.ConGarantia, 1500m, garantias: [new { lineaId = c.ManoObra, dias = 30 }, new { lineaId = c.Refaccion, dias = 90, uso = 5000m, condiciones = "No cubre mal uso" }],
            autorizacion: null);
        if (entregada.Estado == HttpStatusCode.PreconditionRequired)
        {
            var solicitud = entregada.Propiedad("solicitudId")!;
            Assert.True((await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", quien.Gerente, new { motivo = "Cliente de confianza" })).Estado == HttpStatusCode.OK);
            entregada = await EntregarAsync(
                c, quien.ConGarantia, 1500m, garantias: [new { lineaId = c.ManoObra, dias = 30 }, new { lineaId = c.Refaccion, dias = 90, uso = 5000m, condiciones = "No cubre mal uso" }],
                autorizacion: solicitud);
        }

        Assert.True(entregada.Estado == HttpStatusCode.OK, entregada.Texto);
        var hoyLocal = DateOnly.Parse(entregada.Cuerpo.GetProperty("garantias")[0].GetProperty("desde").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime).AddDays(1), hoyLocal);

        // Recién entregadas: las dos activas; el mecánico no ve la lista (403); filtros por unidad, cliente y activas.
        var ruta = $"/api/v1/tal/garantias?unidadId={x.M.Unidad}";
        var lista = await e.ObtenerAsync(ruta, quien.Asesor);
        Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
        Assert.Equal(2, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.All(lista.Cuerpo.GetProperty("datos").EnumerateArray(), g => Assert.True(g.GetProperty("activa").GetBoolean()));
        var mo = lista.Cuerpo.GetProperty("datos").EnumerateArray().Single(g => g.GetProperty("lineaId").GetString() == c.ManoObra);
        Assert.Equal(("manoObra", x.Orden), (mo.GetProperty("tipo").GetString(), mo.GetProperty("ordenId").GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(ruta, x.Mecanico)).Estado);
        Assert.Equal(0, (await e.ObtenerAsync($"/api/v1/tal/garantias?clienteId={EscenarioTaller.NuevoId()}", quien.Asesor)).Cuerpo.GetProperty("total").GetInt32());

        // IT-648: con activas=true se ordena por la que vence antes, antes de paginar; sin activas, por fecha de entrega (la más reciente primero).
        async Task<string[]> LineasAsync(string filtro) =>
            [.. (await e.ObtenerAsync($"{ruta}{filtro}", quien.Asesor)).Cuerpo.GetProperty("datos").EnumerateArray().Select(g => g.GetProperty("lineaId").GetString()!)];
        Task GarantiaAsync(string linea, string cambios) => e.EjecutarAsync($"UPDATE tal_garantia SET {cambios} WHERE orden_linea_id = UUID_TO_BIN('{linea}')");
        string Fecha(int dias) => $"'{hoyLocal.AddDays(dias):yyyy-MM-dd}'";

        // La mano de obra es la entregada antes y la que vence antes.
        await GarantiaAsync(c.ManoObra, $"desde = {Fecha(-10)}, vigente_hasta_fecha = {Fecha(5)}");
        await GarantiaAsync(c.Refaccion, $"vigente_hasta_fecha = {Fecha(60)}");
        Assert.Equal([c.ManoObra], await LineasAsync("&activas=true&tamano=1"));
        Assert.Equal([c.Refaccion], await LineasAsync("&activas=true&tamano=1&pagina=2"));
        Assert.Equal([c.Refaccion, c.ManoObra], await LineasAsync(string.Empty));

        // La que solo vence por uso va después de la que tiene fecha.
        await GarantiaAsync(c.Refaccion, "vigente_hasta_fecha = NULL");
        Assert.Equal([c.ManoObra, c.Refaccion], await LineasAsync("&activas=true"));

        // Con la misma fecha, primero la que tiene uso.
        await GarantiaAsync(c.Refaccion, $"vigente_hasta_fecha = {Fecha(5)}");
        Assert.Equal([c.Refaccion, c.ManoObra], await LineasAsync("&activas=true"));

        // Fecha local: la mano de obra vence el día que la fecha local (no la UTC) lo dice: hasta = ayer local = hoy UTC, vencida (con la fecha UTC seguiría activa).
        var hasta = hoyLocal.AddDays(-1);
        await e.EjecutarAsync($"UPDATE tal_garantia SET vigente_hasta_fecha = '{hasta:yyyy-MM-dd}' WHERE orden_linea_id = UUID_TO_BIN('{c.ManoObra}')");

        // Uso: la unidad pasa el límite de la refacción (1500 + 5000).
        await e.EjecutarAsync($"UPDATE ter_unidad SET lectura_uso = 6500.5 WHERE id = UUID_TO_BIN('{x.M.Unidad}')");
        var despues = (await e.ObtenerAsync(ruta, quien.Asesor)).Cuerpo.GetProperty("datos").EnumerateArray().ToDictionary(g => g.GetProperty("lineaId").GetString()!);
        Assert.Equal((false, "fecha"), (despues[c.ManoObra].GetProperty("activa").GetBoolean(), despues[c.ManoObra].GetProperty("motivoInactiva").GetString()));
        Assert.Equal((false, "uso"), (despues[c.Refaccion].GetProperty("activa").GetBoolean(), despues[c.Refaccion].GetProperty("motivoInactiva").GetString()));
        var activas = await e.ObtenerAsync($"{ruta}&activas=true", quien.Asesor);
        Assert.Equal(0, activas.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, (await e.ObtenerAsync($"{ruta}&activas=false", quien.Asesor)).Cuerpo.GetProperty("total").GetInt32());

        // Comprobante: PDF para quien consulta la orden, aun sin importes; de una orden inexistente, 404.
        var consultor = await e.UsuarioConLimitesAsync("consultorpdf", ["tal.orden.consultar", "tal.orden.consultar_todas"]);
        var pdf = await e.ObtenerAsync($"{Orden(x)}/entrega/pdf", consultor);
        Assert.True(pdf.Estado == HttpStatusCode.OK, pdf.Texto);
        Assert.StartsWith("%PDF", pdf.Texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/tal/ordenes/{EscenarioTaller.NuevoId()}/entrega/pdf", quien.Asesor)).Estado);

        // Lo que lleva: sin precios para nadie; el saldo al entregar (750.00, autorizado) solo con tal.importe.consultar.
        Task<Plataforma.Compartido.Resultado<DatosDelComprobanteDeEntrega>> DatosAsync(string token) =>
            e.EnProcesoAsync(token, s => s.GetRequiredService<ComprobanteDeEntrega>().DatosAsync(Guid.Parse(x.Orden), CancellationToken.None));
        var conImportes = (await DatosAsync(quien.Asesor)).Valor;
        var sinImportes = (await DatosAsync(consultor)).Valor;
        Assert.Equal(("con_saldo", 750m, (decimal?)null), (conImportes.CondicionPago, conImportes.SaldoAlEntregar, sinImportes.SaldoAlEntregar));
        Assert.Equal((1000m, 1500m, "Persona Ficticia Recibe", 2), (conImportes.LecturaIngreso, conImportes.LecturaSalida, conImportes.RecibioNombre, conImportes.Garantias.Count));
        Assert.Equal(1m, conImportes.Piezas.Single().Cantidad);
        Assert.DoesNotContain(GeneradorDePdfDeEntrega.Lineas(sinImportes), l => l.StartsWith("Saldo", StringComparison.Ordinal));
    }
}
