using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-523 (OC-12; SPEC-TAL-003 §6.1 puntos 4 a 7 y 12): solicitar surtido, pendientes, entregar al técnico (sale al entregar, contra la reserva), devolver (compensa), ajustar lo requerido y
/// espera, por HTTP y con existencia, reservado y movimientos comprobados en INV. Literales del contrato escritos aquí (L4); datos ficticios.
/// </summary>
public sealed class SurtidoDeRefaccionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, Tienda T, MundoDeTaller M, string Jefe, string Almacenista, string Orden, string TecnicoId, string MecanicoToken);

    private static readonly string[] PermisosDelJefe =
    [
        .. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.presupuesto.registrar_autorizacion", "tal.importe.consultar", "tal.refaccion.solicitar",
    ];

    private static readonly string[] PermisosDelAlmacenista =
        ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.refaccion.entregar", "tal.refaccion.devolver"];

    private static string Orden(Marco x) => $"{EscenarioTaller.Ruta}/{x.Orden}";

    private static string Entregas(Marco x, string linea) => $"{Orden(x)}/lineas/{linea}/entregas";

    private static string Devoluciones(Marco x, string linea) => $"{Orden(x)}/lineas/{linea}/devoluciones";

    /// <summary>Orden con recepción sin firma (motivo), un técnico mecánico y un almacenista; el técnico queda como responsable después de autorizar.</summary>
    private async Task<Marco> MarcoAsync(bool sinInventario = false)
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        if (sinInventario)
        {
            await Transversales.ModulosApagados.DeshabilitarAsync(e, "com", "inv");
        }

        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", PermisosDelJefe);
        var almacenista = await e.UsuarioConLimitesAsync("almacenista", PermisosDelAlmacenista);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar", "tal.refaccion.solicitar"]);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Marco(e, t, m, jefe, almacenista, orden, tecnico.Propiedad("id")!, await e.TokenDeAsync("mecanico"));
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var motivo = await e.PublicarAsync($"{Orden(x)}/recepcion/aceptacion", m.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(x) });
        Assert.True(motivo.Estado == HttpStatusCode.OK, motivo.Texto);
        return x;
    }

    private static async Task<int> VersionAsync(Marco x)
    {
        var r = await x.E.ObtenerAsync(Orden(x), x.M.Asesor);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("version").GetInt32();
    }

    private static async Task<string> EstadoAsync(Marco x) => (await x.E.ObtenerAsync(Orden(x), x.M.Asesor)).Propiedad("estado")!;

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

    private static Task<RespuestaHttp> EntregarAsync(Marco x, string linea, decimal cantidad, string? entregaId = null, string? clave = null, string? token = null, string? tecnico = null, string? almacen = null) =>
        x.E.ConClaveAsync(
            HttpMethod.Post, Entregas(x, linea), token ?? x.Almacenista, new { entregaId = entregaId ?? EscenarioTaller.NuevoId(), cantidad, tecnicoId = tecnico ?? x.TecnicoId, almacenId = almacen },
            clave ?? EscenarioTaller.NuevoId());

    private static Task<RespuestaHttp> DevolverAsync(
        Marco x, string linea, string entrega, decimal cantidad, string motivo, string condicion, bool? reponer, string? nota = null, string? destino = null, string? devolucionId = null) =>
        x.E.ConClaveAsync(
            HttpMethod.Post, Devoluciones(x, linea), x.Almacenista,
            new { devolucionId = devolucionId ?? EscenarioTaller.NuevoId(), entregaOriginalId = entrega, cantidad, motivo, condicion, reponer, tecnicoId = x.TecnicoId, almacenDestinoId = destino, nota },
            EscenarioTaller.NuevoId());

    private static decimal Num(RespuestaHttp r, string campo) => r.Cuerpo.GetProperty(campo).GetDecimal();

    private static Task<decimal> SaldoAsync(Marco x, string concepto, string almacen) =>
        x.E.ConsultarEscalarAsync<decimal>($"SELECT COALESCE(SUM(existencia), 0) FROM inv_saldo WHERE concepto_id = UUID_TO_BIN('{concepto}') AND almacen_id = UUID_TO_BIN('{almacen}')");

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_06_AC_TAL_07_surtido_parcial_sale_al_entregar_contra_una_sola_reserva_y_la_espera_se_resuelve_sola()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-SUR-BAL", 812.37m, existencia: 3m, costo: 400m);
        var linea = (await AutorizadaAsync(x, ("refaccion", pieza, 4m)))[0];
        Assert.Equal("enEsperaRefaccion", await EstadoAsync(x)); // autorizadas 4, hay 3: faltante 1
        var salidasAntes = await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'");
        Assert.Equal(0, salidasAntes); // autorizar no saca (regla dura 10)

        var primera = await EntregarAsync(x, linea, 2m);
        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);
        Assert.Equal(2m, Num(primera, "consumida"));
        Assert.Equal(2m, Num(primera, "pendiente"));
        Assert.Equal(1m, Num(primera, "reservada"));
        Assert.Equal(1m, Num(primera, "porSurtir"));
        Assert.False(primera.Cuerpo.TryGetProperty("costoUnitario", out _));
        var segunda = await EntregarAsync(x, linea, 1m);
        Assert.True(segunda.Estado == HttpStatusCode.Created, segunda.Texto);

        // Sin existencia: 422 BR-INV-006 con lo disponible y nada cambia (ni estado, ni movimientos, ni entrega).
        var version = await VersionAsync(x);
        var sinExistencia = await EntregarAsync(x, linea, 1m);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinExistencia.Estado);
        Assert.Equal("BR-INV-006", sinExistencia.Codigo);
        Assert.Equal(0m, Num(sinExistencia, "disponible"));
        Assert.Equal("enEsperaRefaccion", await EstadoAsync(x));
        Assert.Equal(version, await VersionAsync(x));
        Assert.Equal(2, await e.ContarAsync("tal_entrega_refaccion"));

        // Llega una pieza; la entrega completa la misma reserva (ya consumida, K1), sale y la orden deja la espera.
        Assert.True((await e.EntradaAsync(x.T.Admin, pieza, x.T.Almacen, 1m, 400m)).EsCorrecto);
        var cuarta = await EntregarAsync(x, linea, 1m);
        Assert.True(cuarta.Estado == HttpStatusCode.Created, cuarta.Texto);
        Assert.Equal("enProceso", cuarta.Propiedad("estadoOrden"));
        Assert.Equal(0m, Num(cuarta, "pendiente"));

        // Nada más: BR-TAL-008 con pendiente, aunque haya existencia.
        Assert.True((await e.EntradaAsync(x.T.Admin, pieza, x.T.Almacen, 5m, 400m)).EsCorrecto);
        var excede = await EntregarAsync(x, linea, 1m);
        Assert.Equal("BR-TAL-008", excede.Codigo);
        Assert.Equal(0m, Num(excede, "pendiente"));

        Assert.Equal(3, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden' AND origen_tipo = 'tal.entrega_refaccion'"));
        Assert.Equal(1, await e.ContarAsync("inv_reserva", "origen_tipo = 'tal.orden_linea'"));
        Assert.Equal(1, await e.ContarAsync("inv_reserva", "estado = 'consumida' AND cantidad_consumida = 4"));
        Assert.Equal(5m, await SaldoAsync(x, pieza, x.T.Almacen)); // 3 + 1 + 5 − 4
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "cantidad_consumida = 4 AND estado = 'autorizada'"));
        Assert.Equal(3, await e.ContarAsync("tal_entrega_refaccion", "sentido = 'entrega' AND movimiento_id IS NOT NULL AND costo_unitario IS NOT NULL"));
        Assert.Equal(3, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.refaccion.entregada'"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.refaccion.entregada' AND JSON_REMOVE(cuerpo, '$.filas') LIKE '%costo%'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.actualizada' AND JSON_EXTRACT(cuerpo, '$.estado') = 'en_proceso'")
            + await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.actualizada' AND JSON_EXTRACT(cuerpo, '$.estado') = 'enProceso'"));
        Assert.Equal(3, await e.ContarAsync("core_bitacora", "entidad = 'tal_entrega_refaccion' AND accion = 'entregar'"));
        Assert.Equal(3, await e.ContarAsync("tal_orden_evento", "accion = 'refaccion_entregada'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'revisar_espera' AND estado_anterior = 'en_espera_refaccion' AND estado_nuevo = 'en_proceso'"));

        var lista = await e.ObtenerAsync(Entregas(x, linea), x.M.Asesor);
        Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
        Assert.Equal(3, lista.Cuerpo.GetProperty("elementos").GetArrayLength());
        Assert.DoesNotContain("costo", lista.Texto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_TAL_mismo_entregaId_con_otra_clave_es_409_y_con_la_misma_clave_la_misma_respuesta_un_solo_movimiento()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-SUR-IDE", 99.41m, existencia: 5m);
        var linea = (await AutorizadaAsync(x, ("refaccion", pieza, 3m)))[0];
        var id = EscenarioTaller.NuevoId();
        var clave = EscenarioTaller.NuevoId();
        var primera = await EntregarAsync(x, linea, 1m, id, clave);
        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);
        var repetida = await EntregarAsync(x, linea, 1m, id, clave);
        Assert.Equal(HttpStatusCode.Created, repetida.Estado);
        Assert.Equal(primera.Propiedad("movimientoId"), repetida.Propiedad("movimientoId"));
        var otraClave = await EntregarAsync(x, linea, 1m, id);
        Assert.Equal(HttpStatusCode.Conflict, otraClave.Estado);
        Assert.Equal("tal.entrega_refaccion.ya_registrada", otraClave.Codigo);
        Assert.Equal(id, otraClave.Cuerpo.GetProperty("entrega").GetProperty("id").GetString());
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
        Assert.Equal(1, await e.ContarAsync("tal_entrega_refaccion"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.refaccion.entregada'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_TAL_003_validaciones_de_entrega_tecnico_almacen_permiso_y_alcance()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-SUR-VAL", 45.19m, existencia: 5m);
        var servicio = await e.ProductoAsync(x.T, "TAL-SUR-MO", 251.37m, tipo: "servicio");
        var ids = await AutorizadaAsync(x, ("refaccion", pieza, 2m), ("manoObra", servicio, 1m));

        Assert.Equal("BR-TAL-003", (await EntregarAsync(x, ids[1], 1m)).Codigo); // mano de obra
        Assert.Equal("tal.refaccion.almacen_distinto", (await EntregarAsync(x, ids[0], 1m, almacen: EscenarioTaller.NuevoId())).Codigo);
        var (otro, _) = await e.CrearUsuarioConRolAsync("otro-mecanico", ["tal.orden.consultar"]);
        var otroTecnico = (await e.PublicarAsync("/api/v1/tal/tecnicos", x.M.Asesor, new { usuarioId = otro.Id })).Propiedad("id")!;
        Assert.Equal("tal.tecnico.no_asignado", (await EntregarAsync(x, ids[0], 1m, tecnico: otroTecnico)).Codigo);
        Assert.Equal("core.datos_invalidos", (await EntregarAsync(x, ids[0], 0m)).Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, (await EntregarAsync(x, ids[0], 1m, token: x.MecanicoToken)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await EntregarAsync(x, EscenarioTaller.NuevoId(), 1m)).Estado);

        // Mecánico sin la orden asignada: no existe para él (alcance del técnico); asignado, sí la ve.
        var (ajeno, _) = await e.CrearUsuarioConRolAsync("mecanico-ajeno", ["tal.orden.consultar"]);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync(Entregas(x, ids[0]), await e.TokenDeAsync("mecanico-ajeno"))).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(Entregas(x, ids[0]), x.MecanicoToken)).Estado);
        Assert.NotEqual(Guid.Empty, ajeno.Id);
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_08_devolver_compensa_sobrante_sin_reposicion_y_danada_con_reposicion_al_no_vendible()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var noVendible = await e.PublicarAsync("/api/v1/inv/almacenes", x.T.Admin, new { clave = "DANADOS", nombre = "Piezas dañadas", tipo = "noVendible" });
        Assert.True(noVendible.Estado == HttpStatusCode.Created, noVendible.Texto);
        var danados = noVendible.Propiedad("id")!;
        var pieza = await e.ProductoAsync(x.T, "TAL-SUR-DEV", 318.73m, existencia: 6m, costo: 150m);
        var linea = (await AutorizadaAsync(x, ("refaccion", pieza, 4m)))[0];
        var entrega = await EntregarAsync(x, linea, 3m);
        Assert.True(entrega.Estado == HttpStatusCode.Created, entrega.Texto);
        var entregaId = entrega.Propiedad("entregaId")!;

        // Validaciones: reponer sin valor por omisión, más de lo devolvible, entrega de otra línea, dañada vendible.
        Assert.Equal("core.datos_invalidos", (await DevolverAsync(x, linea, entregaId, 1m, "sobrante", "vendible", null)).Codigo);
        var mayor = await DevolverAsync(x, linea, entregaId, 4m, "sobrante", "vendible", false);
        Assert.Equal("BR-TAL-009", mayor.Codigo);
        Assert.Equal(3m, Num(mayor, "devolvible"));
        Assert.Equal("tal.devolucion.entrega_no_valida", (await DevolverAsync(x, linea, EscenarioTaller.NuevoId(), 1m, "sobrante", "vendible", false)).Codigo);
        Assert.Equal("core.datos_invalidos", (await DevolverAsync(x, linea, entregaId, 1m, "danada", "vendible", true, "Golpe")).Codigo);

        // Sobrante: vuelve al almacén de venta al costo de salida, baja lo consumido y sube lo no requerido (no se cobra); lo pendiente no cambia.
        var sobrante = await DevolverAsync(x, linea, entregaId, 1m, "sobrante", "vendible", false);
        Assert.True(sobrante.Estado == HttpStatusCode.Created, sobrante.Texto);
        Assert.Equal(2m, Num(sobrante, "consumida"));
        Assert.Equal(1m, Num(sobrante, "noRequerida"));
        Assert.Equal(1m, Num(sobrante, "pendiente"));
        Assert.Equal(4m, await SaldoAsync(x, pieza, x.T.Almacen)); // 6 − 3 + 1

        // Dañada con reposición: entra al no vendible, vuelve a quedar pendiente y se reserva lo que haya.
        var danada = await DevolverAsync(x, linea, entregaId, 1m, "danada", "noVendible", true, "Se rompió al instalar");
        Assert.True(danada.Estado == HttpStatusCode.Created, danada.Texto);
        Assert.Equal(1m, Num(danada, "consumida"));
        Assert.Equal(2m, Num(danada, "pendiente"));
        Assert.Equal(2m, Num(danada, "reservada"));
        Assert.Equal(4m, await SaldoAsync(x, pieza, x.T.Almacen));
        Assert.Equal(1m, await SaldoAsync(x, pieza, danados));
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", $"tipo = 'entrada_devolucion_taller' AND almacen_id = UUID_TO_BIN('{danados}') AND costo_unitario = 150"));
        Assert.Equal(2, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_devolucion_taller' AND compensa_a_id IS NOT NULL"));

        // Ya no queda nada de esa entrega: 1 devolvible; dos más, 422.
        Assert.Equal(1m, Num(await DevolverAsync(x, linea, entregaId, 2m, "sobrante", "vendible", false), "devolvible"));

        // La reposición se entrega: consumida 3 y no requerida 1 = autorizada 4.
        var repuesta = await EntregarAsync(x, linea, 2m);
        Assert.True(repuesta.Estado == HttpStatusCode.Created, repuesta.Texto);
        Assert.Equal(0m, Num(repuesta, "pendiente"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "cantidad_consumida = 3 AND cantidad_no_requerida = 1"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.refaccion.devuelta'"));
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'tal_entrega_refaccion' AND accion = 'devolver'"));
        Assert.Equal(2, await e.ContarAsync("tal_entrega_refaccion", "sentido = 'devolucion' AND entrega_original_id IS NOT NULL AND movimiento_id IS NOT NULL"));
    }

    [Fact(Timeout = 300_000)]
    public async Task Ajustar_lo_requerido_libera_y_vuelve_a_reservar_y_cancela_la_linea_sin_consumo()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-SUR-AJU", 77.19m, existencia: 10m);
        var otra = await e.ProductoAsync(x.T, "TAL-SUR-AJ2", 33.71m, existencia: 10m);
        var ids = await AutorizadaAsync(x, ("refaccion", pieza, 4m), ("refaccion", otra, 2m));
        var ruta = $"{Orden(x)}/lineas/{ids[0]}/ajustar-requerido";
        Assert.True((await EntregarAsync(x, ids[0], 1m)).Estado == HttpStatusCode.Created);

        var vieja = await VersionAsync(x) - 1;
        Assert.Equal(HttpStatusCode.Conflict, (await x.E.ConClaveAsync(HttpMethod.Post, ruta, x.Jefe, new { cantidadNoRequerida = 1m, motivo = "Ya no hace falta", version = vieja }, EscenarioTaller.NuevoId())).Estado);
        var excede = await x.E.ConClaveAsync(HttpMethod.Post, ruta, x.Jefe, new { cantidadNoRequerida = 3.5m, motivo = "Ya no hace falta", version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.Equal("tal.refaccion.no_requerida_excede", excede.Codigo);
        Assert.Equal(3m, Num(excede, "maximo"));

        // Subirlo a 3: pendiente 0, la reserva sobrante se libera.
        var subir = await x.E.ConClaveAsync(HttpMethod.Post, ruta, x.Jefe, new { cantidadNoRequerida = 3m, motivo = "Ya no hace falta", version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(subir.Estado == HttpStatusCode.OK, subir.Texto);
        Assert.Equal(0m, subir.Cuerpo.GetProperty("linea").GetProperty("pendiente").GetDecimal());
        Assert.Equal("autorizada", subir.Cuerpo.GetProperty("linea").GetProperty("estado").GetString()); // consumió una: no se cancela
        Assert.Equal(0, await e.ContarAsync("inv_reserva", $"origen_linea_id = UUID_TO_BIN('{ids[0]}') AND estado = 'activa' AND cantidad - cantidad_consumida > 0"));

        // Bajarlo a 1: vuelven a reservarse 2.
        var bajar = await x.E.ConClaveAsync(HttpMethod.Post, ruta, x.Jefe, new { cantidadNoRequerida = 1m, motivo = "Sí hacen falta", version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(bajar.Estado == HttpStatusCode.OK, bajar.Texto);
        Assert.Equal(2m, bajar.Cuerpo.GetProperty("linea").GetProperty("reservada").GetDecimal());

        // Todo lo de la otra línea, sin consumo: cancelada con ese motivo y sin reserva.
        var cancelar = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/lineas/{ids[1]}/ajustar-requerido", x.Jefe, new { cantidadNoRequerida = 2m, motivo = "El cliente trae la suya", version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(cancelar.Estado == HttpStatusCode.OK, cancelar.Texto);
        Assert.Equal("cancelada", cancelar.Cuerpo.GetProperty("linea").GetProperty("estado").GetString());
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "estado = 'cancelada' AND motivo_cancelacion = 'El cliente trae la suya'"));
        Assert.Equal(1, await e.ContarAsync("inv_reserva", $"origen_linea_id = UUID_TO_BIN('{ids[1]}') AND estado = 'liberada'"));
        Assert.Equal(3, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.surtido.actualizado'"));
        Assert.Equal(3, await e.ContarAsync("tal_orden_evento", "accion = 'requerido_ajustado'"));
        Assert.Equal("BR-TAL-003", (await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/lineas/{ids[1]}/ajustar-requerido", x.Jefe, new { cantidadNoRequerida = 0m, motivo = "Otra vez", version = await VersionAsync(x) }, EscenarioTaller.NuevoId())).Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task Solicitar_surtido_conserva_la_primera_hora_y_pendientes_de_surtir_lista_primero_lo_solicitado()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var a = await e.ProductoAsync(x.T, "TAL-SUR-SA", 12.37m, existencia: 1m);
        var b = await e.ProductoAsync(x.T, "TAL-SUR-SB", 21.73m, existencia: 5m);
        var ids = await AutorizadaAsync(x, ("refaccion", a, 2m), ("refaccion", b, 1m));
        var ruta = $"{Orden(x)}/solicitudes-surtido";

        Assert.Equal("BR-TAL-003", (await x.E.ConClaveAsync(HttpMethod.Post, ruta, x.MecanicoToken, new { lineas = new[] { EscenarioTaller.NuevoId() } }, EscenarioTaller.NuevoId())).Codigo);
        var solicitada = await x.E.ConClaveAsync(HttpMethod.Post, ruta, x.MecanicoToken, new { lineas = new[] { ids[1] }, nota = "Urgente" }, EscenarioTaller.NuevoId());
        Assert.True(solicitada.Estado == HttpStatusCode.OK, solicitada.Texto);
        var hora = solicitada.Cuerpo.GetProperty("lineas")[0].GetProperty("solicitadaEn").GetString();
        var otraVez = await x.E.ConClaveAsync(HttpMethod.Post, ruta, x.MecanicoToken, new { lineas = new[] { ids[1] } }, EscenarioTaller.NuevoId());
        Assert.Equal(hora, otraVez.Cuerpo.GetProperty("lineas")[0].GetProperty("solicitadaEn").GetString());
        Assert.Equal("Urgente", otraVez.Cuerpo.GetProperty("lineas")[0].GetProperty("nota").GetString());
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));

        var pendientes = await e.ObtenerAsync("/api/v1/tal/surtido-pendiente", x.Almacenista);
        Assert.True(pendientes.Estado == HttpStatusCode.OK, pendientes.Texto);
        var filas = pendientes.Cuerpo.GetProperty("datos");
        Assert.Equal(2, filas.GetArrayLength());
        Assert.Equal(ids[1], filas[0].GetProperty("lineaId").GetString()); // lo solicitado primero
        Assert.Equal(ids[0], filas[1].GetProperty("lineaId").GetString());
        Assert.Equal(1m, filas[1].GetProperty("reservada").GetDecimal());
        Assert.Equal(1m, filas[1].GetProperty("porSurtir").GetDecimal());
        Assert.Equal(0m, filas[1].GetProperty("disponible").GetDecimal());
        Assert.Equal("Persona mecanico", filas[0].GetProperty("tecnicoResponsable").GetProperty("nombre").GetString());
        Assert.DoesNotContain("precio", pendientes.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/tal/surtido-pendiente?solicitadas=true", x.Almacenista)).Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/tal/surtido-pendiente?q=TAL-SUR-SA", x.Almacenista)).Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/tal/surtido-pendiente", x.MecanicoToken)).Estado);

        // Entregada la solicitada, sale de la lista; sin nada pendiente, solicitar es 422.
        Assert.True((await EntregarAsync(x, ids[1], 1m)).Estado == HttpStatusCode.Created);
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/tal/surtido-pendiente", x.Almacenista)).Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.Equal("tal.refaccion.nada_pendiente", (await x.E.ConClaveAsync(HttpMethod.Post, ruta, x.MecanicoToken, new { lineas = new[] { ids[1] } }, EscenarioTaller.NuevoId())).Codigo);
        Assert.Equal(2, await e.ContarAsync("tal_orden_evento", "accion = 'surtido_solicitado'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_11_entregas_a_la_vez_no_pasan_de_lo_autorizado()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-SUR-CON", 5.31m, existencia: 30m);
        var linea = (await AutorizadaAsync(x, ("refaccion", pieza, 5m)))[0];
        var respuestas = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => EntregarAsync(x, linea, 1m)));
        Assert.Equal(5, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
        Assert.All(respuestas.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.Equal("BR-TAL-008", r.Codigo));
        Assert.Equal(5, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "cantidad_consumida = 5"));
        Assert.Equal(25m, await SaldoAsync(x, pieza, x.T.Almacen));
    }

    [Fact(Timeout = 300_000)]
    public async Task PI_TAL_09_sin_inventario_la_orden_completa_su_surtido_sin_movimientos()
    {
        var x = await MarcoAsync(sinInventario: true);
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-SUR-NUL", 64.83m);
        var linea = (await AutorizadaAsync(x, ("refaccion", pieza, 2m)))[0];
        Assert.Equal("autorizada", await EstadoAsync(x));
        var entrega = await EntregarAsync(x, linea, 2m);
        Assert.True(entrega.Estado == HttpStatusCode.Created, entrega.Texto);
        Assert.Equal(JsonValueKind.Null, entrega.Cuerpo.GetProperty("movimientoId").ValueKind);
        Assert.Equal(0m, Num(entrega, "pendiente"));
        var devuelta = await DevolverAsync(x, linea, entrega.Propiedad("entregaId")!, 1m, "sobrante", "vendible", false);
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        Assert.Equal(0, await e.ContarAsync("inv_movimiento"));
        Assert.Equal(0, await e.ContarAsync("inv_reserva"));
        Assert.Equal(2, await e.ContarAsync("tal_entrega_refaccion", "movimiento_id IS NULL"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "cantidad_consumida = 1 AND cantidad_no_requerida = 1"));
    }
}
