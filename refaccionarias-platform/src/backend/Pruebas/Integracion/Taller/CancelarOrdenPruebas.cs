using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-531 (OC-16; SPEC-TAL-001 §6 «Cancelar» y §12 punto 7; SPEC-TAL-004 §6.1 punto 9 y §14.3): cancelar la orden con reservas, anticipos, autorización con límite 0 y la clasificación de lo
/// que no regresa, por HTTP y con reservas, existencias y movimientos comprobados en INV. Literales del contrato escritos aquí (L4); datos ficticios.
/// </summary>
public sealed class CancelarOrdenPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, Tienda T, MundoDeTaller M, string Jefe, string Almacenista, string Gerente, string Orden, string TecnicoId);

    private static readonly string[] PermisosDelJefe =
    [
        .. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.presupuesto.registrar_autorizacion", "tal.importe.consultar", "tal.refaccion.solicitar", "tal.orden.cancelar",
    ];

    private static string Orden(Marco x, string? orden = null) => $"{EscenarioTaller.Ruta}/{orden ?? x.Orden}";

    private async Task<Marco> MarcoAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", PermisosDelJefe);
        var almacenista = await e.UsuarioConLimitesAsync("almacenista", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.refaccion.entregar", "tal.refaccion.devolver"]);
        var gerente = await e.UsuarioConLimitesAsync("gerente", ["tal.consumo_no_cobrado.autorizar", "tal.orden.cancelacion.autorizar"]);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar"]);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Marco(e, t, m, jefe, almacenista, gerente, orden, tecnico.Propiedad("id")!);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var motivo = await e.PublicarAsync($"{Orden(x)}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(x) });
        Assert.True(motivo.Estado == HttpStatusCode.OK, motivo.Texto);
        return x;
    }

    private static async Task<int> VersionAsync(Marco x, string? orden = null)
    {
        var r = await x.E.ObtenerAsync(Orden(x, orden), x.M.Asesor);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("version").GetInt32();
    }

    /// <summary>Presupuesta, envía y autoriza todo; asigna al técnico como responsable. Devuelve los identificadores de las líneas.</summary>
    private static async Task<string[]> AutorizadaAsync(Marco x, params (string Tipo, string Concepto, decimal Cantidad)[] lineas)
    {
        var crear = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/presupuestos", x.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(crear.Estado == HttpStatusCode.Created, crear.Texto);
        var version = crear.Cuerpo.GetProperty("version").GetInt32();
        foreach (var (tipo, concepto, cantidad) in lineas)
        {
            var l = await x.E.ConClaveAsync(
                HttpMethod.Post, $"{Orden(x)}/lineas", x.Jefe, new { lineaId = EscenarioTaller.NuevoId(), tipo, conceptoId = concepto, cantidad, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
            Assert.True(l.Estado == HttpStatusCode.Created, l.Texto);
        }

        var borrador = await x.E.ObtenerAsync($"{Orden(x)}/presupuestos/{version}", x.Jefe);
        var enviado = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/presupuestos/{version}/enviar", x.Jefe, new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await VersionAsync(x) },
            EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        string[] ids = [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)];
        var autorizada = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/autorizaciones", x.Jefe,
            new
            {
                autorizacionId = EscenarioTaller.NuevoId(),
                presupuestoVersion = version,
                presupuestoHuella = enviado.Propiedad("huella"),
                resultado = "total",
                lineasAutorizadas = ids,
                lineasRechazadas = Array.Empty<string>(),
                autorizo = "Chofer Ficticio",
                medio = "telefono",
                observaciones = "Autoriza por llamada",
                version = await VersionAsync(x),
            }, EscenarioTaller.NuevoId());
        Assert.True(autorizada.Estado == HttpStatusCode.Created, autorizada.Texto);
        var asignada = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/asignaciones", x.M.Asesor,
            new { asignacionId = EscenarioTaller.NuevoId(), papel = "responsable", tecnicoId = x.TecnicoId, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(asignada.Estado == HttpStatusCode.Created, asignada.Texto);
        return ids;
    }

    private static async Task<string> EntregarAsync(Marco x, string linea, decimal cantidad)
    {
        var r = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/lineas/{linea}/entregas", x.Almacenista, new { entregaId = EscenarioTaller.NuevoId(), cantidad, tecnicoId = x.TecnicoId }, EscenarioTaller.NuevoId());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("entregaId")!;
    }

    private static Task<RespuestaHttp> DevolverAsync(Marco x, string linea, string entrega, decimal cantidad) =>
        x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/lineas/{linea}/devoluciones", x.Almacenista,
            new { devolucionId = EscenarioTaller.NuevoId(), entregaOriginalId = entrega, cantidad, motivo = "sobrante", condicion = "vendible", reponer = false, tecnicoId = x.TecnicoId },
            EscenarioTaller.NuevoId());

    private static async Task<RespuestaHttp> CancelarAsync(Marco x, string token, string? orden = null, string motivo = "El cliente desiste", string? autorizacion = null, int? version = null, string? clave = null) =>
        await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x, orden)}/cancelar", token, new { motivo, autorizacionId = autorizacion, version = version ?? await VersionAsync(x, orden) }, clave ?? EscenarioTaller.NuevoId());

    private static async Task<RespuestaHttp> ClasificarAsync(Marco x, string linea, decimal cantidad, string clasificacion, string? autorizacion = null) =>
        await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/clasificar-consumo", x.Jefe,
            new { consumos = new[] { new { lineaId = linea, cantidad, clasificacion, motivo = "Se abrió y no puede volver" } }, autorizacionId = autorizacion, version = await VersionAsync(x) },
            EscenarioTaller.NuevoId());

    private static async Task<string> AprobarAsync(Marco x, RespuestaHttp pide, string accion, decimal valor)
    {
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.Equal(accion, pide.Propiedad("accion"));
        Assert.Equal(valor, pide.Cuerpo.GetProperty("valorSolicitado").GetDecimal());
        var solicitud = pide.Propiedad("solicitudId")!;
        var aprobada = await x.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", x.Gerente, new { motivo = "Revisado con el cliente" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        return solicitud;
    }

    private static Task<decimal> SaldoAsync(Marco x, string concepto) =>
        x.E.ConsultarEscalarAsync<decimal>($"SELECT COALESCE(SUM(existencia), 0) FROM inv_saldo WHERE concepto_id = UUID_TO_BIN('{concepto}') AND almacen_id = UUID_TO_BIN('{x.T.Almacen}')");

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_19_CP_TAL_71_BR_TAL_017_BR_TAL_021_cancelar_con_piezas_entregadas_devolver_clasificar_y_soltar_las_reservas()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var r = await e.ProductoAsync(x.T, "TAL-CAN-R", 250m, existencia: 2m, costo: 120m);
        var q = await e.ProductoAsync(x.T, "TAL-CAN-Q", 90m, existencia: 10m, costo: 40m);
        var lineas = await AutorizadaAsync(x, ("refaccion", r, 3m), ("refaccion", q, 4m));
        var (lineaR, lineaQ) = (lineas[0], lineas[1]);
        Assert.Equal(2, await e.ContarAsync("inv_reserva", "estado = 'activa'"));
        var entregaR = await EntregarAsync(x, lineaR, 2m);
        var entregaQ = await EntregarAsync(x, lineaQ, 1m);

        // Piezas sin devolver ni clasificar: 422 con todas las líneas (CP-TAL-71). La orden no cambia.
        var sinResolver = await CancelarAsync(x, x.Jefe);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-017"), (sinResolver.Estado, sinResolver.Codigo));
        Assert.Equal(2, sinResolver.Cuerpo.GetProperty("lineas").GetArrayLength());
        Assert.Equal(
            1m, sinResolver.Cuerpo.GetProperty("lineas").EnumerateArray().Single(l => l.GetProperty("lineaId").GetString() == lineaQ).GetProperty("sinClasificar").GetDecimal());

        // No se clasifica más de lo consumido (BR-TAL-021).
        var demas = await ClasificarAsync(x, lineaQ, 2m, "cargoInterno");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-021"), (demas.Estado, demas.Codigo));

        // R se devuelve sin reposición; Q se abrió: cargo interno con autorización por 90.00 (el mismo 428 del cierre).
        var devuelta = await DevolverAsync(x, lineaR, entregaR, 2m);
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        var solicitud = await AprobarAsync(x, await ClasificarAsync(x, lineaQ, 1m, "cargoInterno"), "tal.consumo_no_cobrado.autorizar", 90m);
        Assert.Equal(0, await e.ContarAsync("tal_consumo_no_cobrado"));
        var clasificada = await ClasificarAsync(x, lineaQ, 1m, "cargoInterno", solicitud);
        Assert.True(clasificada.Estado == HttpStatusCode.OK, clasificada.Texto);
        Assert.Equal("cargoInterno", clasificada.Cuerpo.GetProperty("consumos")[0].GetProperty("clasificacion").GetString());
        Assert.Equal(1, await e.ContarAsync("tal_consumo_no_cobrado", $"clasificacion = 'cargo_interno' AND cantidad = 1 AND autorizacion_id = UUID_TO_BIN('{solicitud}')"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.consumo.clasificado'"));

        // Lo clasificado ya no regresa por la devolución con la orden abierta.
        Assert.Equal("tal.devolucion.consumo_clasificado", (await DevolverAsync(x, lineaQ, entregaQ, 1m)).Codigo);

        // Cancelar (fila 20): se sueltan las reservas, no se mueve existencia y no nace documento; Q conserva su consumo.
        var movimientos = await e.ContarAsync("inv_movimiento");
        var cancelada = await CancelarAsync(x, x.Jefe);
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);
        Assert.Equal("cancelada", cancelada.Propiedad("estado"));
        Assert.Equal("El cliente desiste", cancelada.Cuerpo.GetProperty("cancelacion").GetProperty("motivo").GetString());
        Assert.Equal(0, await e.ContarAsync("inv_reserva", "estado = 'activa'"));
        Assert.Equal(movimientos, await e.ContarAsync("inv_movimiento"));
        Assert.Equal((2m, 9m), (await SaldoAsync(x, r), await SaldoAsync(x, q)));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{lineaQ}') AND estado = 'cancelada' AND cantidad_consumida = 1 AND cantidad_cobrada = 0"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{lineaR}') AND estado = 'cancelada' AND cantidad_consumida = 0"));
        Assert.Equal(0, await e.ContarAsync("tal_asignacion", "hasta IS NULL"));
        Assert.Equal(0, await e.ContarAsync("ven_documento"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.cancelada'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'tal_orden' AND accion = 'cancelar'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'cancelar' AND estado_anterior = 'en_espera_refaccion' AND estado_nuevo = 'cancelada'"));

        // Final: no se reabre.
        var otra = await CancelarAsync(x, x.Jefe);
        Assert.Equal((HttpStatusCode.Conflict, "tal.orden.transicion_invalida"), (otra.Estado, otra.Codigo));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_004_limite_0_pide_autorizacion_a_otro_anticipo_con_saldo_validaciones_permiso_otra_sucursal_e_idempotencia()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var asesor0 = await e.UsuarioConLimitesAsync(
            "asesor0", [.. EscenarioTaller.PermisosDelAsesor, "tal.orden.cancelar", "tal.orden.cancelacion.autorizar", "tal.presupuesto.elaborar"],
            new Dictionary<string, decimal> { ["tal.orden.cancelar"] = 0m });

        // Validaciones, permiso y versión.
        Assert.Equal(HttpStatusCode.Forbidden, (await CancelarAsync(x, x.M.Lector)).Estado);
        Assert.Equal("core.datos_invalidos", (await CancelarAsync(x, asesor0, motivo: "No")).Codigo);
        Assert.Equal("core.version_obsoleta", (await CancelarAsync(x, asesor0, version: 99)).Codigo);

        // Un borrador vacío: al cancelar, la versión abierta queda descartada.
        var borrador = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/presupuestos", asesor0, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(borrador.Estado == HttpStatusCode.Created, borrador.Texto);

        // Otra orden del cliente con anticipo con saldo: primero se devuelve en caja (N9).
        var (_, unidad2) = await x.M.OtraUnidadAsync("ECO-2");
        var orden2 = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad2))).Propiedad("id")!;
        await e.SerieAsync(x.T.Admin, "ven.anticipo");
        var caja = await e.UsuarioConLimitesAsync("caja", ["ven.anticipo.recibir"]);
        var recibido = await e.EnProcesoAsync(
            caja, s => s.GetRequiredService<IAnticipos>().RecibirAsync(
                new RecibirAnticipoComando(Guid.CreateVersion7(), Guid.Parse(x.M.Cliente), new OrigenDeDocumento("tal.orden", Guid.Parse(orden2)), null, "Prueba", 500m, null), CancellationToken.None));
        Assert.True(recibido.EsCorrecto, recibido.Error?.Mensaje);
        var conAnticipo = await CancelarAsync(x, x.Jefe, orden2);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.orden.anticipo_pendiente"), (conAnticipo.Estado, conAnticipo.Codigo));
        Assert.Equal(recibido.Valor.Folio, conAnticipo.Cuerpo.GetProperty("folios")[0].GetString());

        // Límite 0: 428 la primera vez; quien pide no se autoriza a sí mismo; otra persona sí.
        var pide = await CancelarAsync(x, asesor0);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.NotEqual(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{pide.Propiedad("solicitudId")}/aprobar", asesor0, new { motivo = "Yo mismo" })).Estado);
        var solicitud = await AprobarAsync(x, pide, "tal.orden.cancelacion.autorizar", 1m);
        var clave = EscenarioTaller.NuevoId();
        var version = await VersionAsync(x);
        var cancelada = await CancelarAsync(x, asesor0, autorizacion: solicitud, version: version, clave: clave);
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);
        Assert.Equal(solicitud, cancelada.Cuerpo.GetProperty("cancelacion").GetProperty("autorizacionId").GetString());
        Assert.Equal(1, await e.ContarAsync("tal_presupuesto", "estado = 'descartado' AND motivo_descarte = 'El cliente desiste'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden", $"estado = 'cancelada' AND cancelacion_autorizacion_id = UUID_TO_BIN('{solicitud}') AND complementario_pendiente = 0"));

        // La misma clave devuelve la misma respuesta sin repetir efectos.
        var repetida = await CancelarAsync(x, asesor0, autorizacion: solicitud, version: version, clave: clave);
        Assert.Equal(HttpStatusCode.OK, repetida.Estado);
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.cancelada'"));

        // Una orden de otra sucursal no existe para la sesión.
        await e.EjecutarAsync($"UPDATE tal_orden SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{orden2}')");
        Assert.Equal(HttpStatusCode.NotFound, (await CancelarAsync(x, x.Jefe, orden2, version: 1)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_TAL_dos_cancelaciones_a_la_vez_con_la_misma_version_una_gana_y_la_otra_409()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-CAN-C", 64.13m, existencia: 5m);
        _ = await AutorizadaAsync(x, ("refaccion", pieza, 2m));
        var version = await VersionAsync(x);
        var dos = await Task.WhenAll(CancelarAsync(x, x.Jefe, version: version), CancelarAsync(x, x.Jefe, version: version));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], dos.Select(r => r.Estado).Order());
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'cancelar'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.cancelada'"));
        Assert.Equal(0, await e.ContarAsync("inv_reserva", "estado = 'activa'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_001_tabla_B_fila_21_en_proceso_tras_completar_la_reserva_y_sin_trabajo_iniciado_se_cancela()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-CAN-F21", 250m, existencia: 0m, costo: 120m);
        var linea = (await AutorizadaAsync(x, ("refaccion", pieza, 1m)))[0];
        Assert.Equal(1, await e.ContarAsync("tal_orden", "estado = 'en_espera_refaccion'"));

        // Fila 11: llega la pieza y la orden pasa a «en proceso» sin que nadie haya empezado (CP-TAL-68).
        Assert.True((await e.EntradaAsync(x.T.Admin, pieza, x.T.Almacen, 1m, 120m)).EsCorrecto);
        var completar = await e.ConClaveAsync(HttpMethod.Post, $"{Orden(x)}/completar-reservas", x.Jefe, new { }, EscenarioTaller.NuevoId());
        Assert.True(completar.Estado == HttpStatusCode.OK, completar.Texto);
        Assert.Equal("enProceso", completar.Propiedad("estadoOrden"));

        var cancelada = await CancelarAsync(x, x.Jefe);
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);
        Assert.Equal("cancelada", cancelada.Propiedad("estado"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'cancelar' AND estado_anterior = 'en_proceso' AND estado_nuevo = 'cancelada'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{linea}') AND estado = 'cancelada'"));
        Assert.Equal(0, await e.ContarAsync("inv_reserva", "estado = 'activa'"));
        Assert.Equal(1m, await SaldoAsync(x, pieza));
    }
}
