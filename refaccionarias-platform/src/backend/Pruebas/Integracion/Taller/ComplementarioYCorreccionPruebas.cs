using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-526 (OC-13; SPEC-TAL-002 §6.1 puntos 4 y 8, casos 8 y 9; §6.4; MC §B y §C): presupuesto complementario con la orden ya autorizada y corrección de una autorización, por HTTP, con
/// reservas y movimientos comprobados en INV. Literales del contrato escritos aquí (L4); datos ficticios e importes con decimales distintivos (L42).
/// </summary>
public sealed class ComplementarioYCorreccionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, Tienda T, MundoDeTaller M, string Jefe, string SinImportes, string Almacenista, string Orden, string TecnicoId);

    private sealed record Enviado(int Version, string Huella, string[] Lineas);

    private static readonly string[] PermisosDelJefe =
    [
        .. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.presupuesto.registrar_autorizacion", "tal.importe.consultar", "tal.refaccion.solicitar",
    ];

    private static string Orden(Marco x) => $"{EscenarioTaller.Ruta}/{x.Orden}";

    private static string Presupuestos(Marco x) => $"{Orden(x)}/presupuestos";

    private async Task<Marco> MarcoAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", PermisosDelJefe);
        var sinImportes = await e.UsuarioConLimitesAsync("registrador", [.. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.registrar_autorizacion"]);
        var almacenista = await e.UsuarioConLimitesAsync("almacenista", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.refaccion.entregar", "tal.refaccion.devolver"]);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar"]);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Marco(e, t, m, jefe, sinImportes, almacenista, orden, tecnico.Propiedad("id")!);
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

    private static async Task<(string Estado, bool Complementario)> OrdenAsync(Marco x)
    {
        var r = await x.E.ObtenerAsync(Orden(x), x.M.Asesor);
        return (r.Propiedad("estado")!, r.Cuerpo.GetProperty("complementarioPendiente").GetBoolean());
    }

    private static async Task<RespuestaHttp> CrearAsync(Marco x, bool complementario) =>
        await x.E.ConClaveAsync(HttpMethod.Post, Presupuestos(x), x.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = complementario, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());

    /// <summary>Agrega las líneas al borrador abierto (versión dada) y lo envía con su total.</summary>
    private static async Task<Enviado> LlenarYEnviarAsync(Marco x, int version, params (string Tipo, string Concepto, decimal Cantidad)[] lineas)
    {
        foreach (var (tipo, concepto, cantidad) in lineas)
        {
            var l = await x.E.ConClaveAsync(
                HttpMethod.Post, $"{Orden(x)}/lineas", x.Jefe, new { lineaId = EscenarioTaller.NuevoId(), tipo, conceptoId = concepto, cantidad, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
            Assert.True(l.Estado == HttpStatusCode.Created, l.Texto);
        }

        var borrador = await x.E.ObtenerAsync($"{Presupuestos(x)}/{version}", x.Jefe);
        var enviado = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Presupuestos(x)}/{version}/enviar", x.Jefe, new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await VersionAsync(x) },
            EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        return new Enviado(version, enviado.Propiedad("huella")!, [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)]);
    }

    private static async Task<RespuestaHttp> DecidirAsync(
        Marco x, Enviado v, string resultado, string[] autorizadas, string[] rechazadas, string? corrige = null, string? motivo = "El cliente cambió de opinión", string? token = null,
        string? id = null, string? clave = null, string medio = "telefono", int? ordenVersion = null) =>
        await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/autorizaciones", token ?? x.Jefe,
            new
            {
                autorizacionId = id ?? EscenarioTaller.NuevoId(),
                presupuestoVersion = v.Version,
                presupuestoHuella = v.Huella,
                resultado,
                lineasAutorizadas = autorizadas,
                lineasRechazadas = rechazadas,
                autorizo = "Chofer Ficticio",
                medio,
                observaciones = "Por llamada",
                corrigeId = corrige,
                motivoCorreccion = corrige is null ? null : motivo,
                version = ordenVersion ?? await VersionAsync(x),
            },
            clave ?? EscenarioTaller.NuevoId());

    private static async Task AsignarAsync(Marco x)
    {
        var asignada = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/asignaciones", x.M.Asesor,
            new { asignacionId = EscenarioTaller.NuevoId(), papel = "responsable", tecnicoId = x.TecnicoId, version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.True(asignada.Estado == HttpStatusCode.Created, asignada.Texto);
    }

    private static Task<RespuestaHttp> EntregarAsync(Marco x, string linea, decimal cantidad) =>
        x.E.ConClaveAsync(HttpMethod.Post, $"{Orden(x)}/lineas/{linea}/entregas", x.Almacenista, new { entregaId = EscenarioTaller.NuevoId(), cantidad, tecnicoId = x.TecnicoId }, EscenarioTaller.NuevoId());

    private static System.Text.Json.JsonElement Linea(RespuestaHttp r, string lineaId) =>
        r.Cuerpo.GetProperty("lineas").EnumerateArray().Single(l => l.GetProperty("lineaId").GetString() == lineaId);

    private static string Id(RespuestaHttp r) => r.Cuerpo.GetProperty("autorizacion").GetProperty("id").GetString()!;

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_17_CP_TAL_59_complementario_con_la_orden_en_proceso_no_cambia_el_estado_no_se_surte_antes_y_lo_rechazado_queda_como_recomendacion()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-CMP-BAL", 812.37m, existencia: 1m, costo: 400m);
        var extra = await e.ProductoAsync(x.T, "TAL-CMP-EXT", 143.29m, existencia: 2m, costo: 70m);
        var servicio = await e.ProductoAsync(x.T, "TAL-CMP-MO", 318.47m, tipo: "servicio");

        // El complementario no nace antes de autorizar.
        var antes = await CrearAsync(x, complementario: true);
        Assert.Equal((HttpStatusCode.Conflict, "tal.presupuesto.estado_no_valido"), (antes.Estado, antes.Codigo));

        // Principal: 2 piezas con 1 en existencia → en espera; llega una y se entregan las dos → en proceso (fila 11).
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(x, complementario: false)).Estado);
        var v1 = await LlenarYEnviarAsync(x, 1, ("refaccion", pieza, 2m));
        Assert.Equal(HttpStatusCode.Created, (await DecidirAsync(x, v1, "total", v1.Lineas, [])).Estado);
        await AsignarAsync(x);
        Assert.True((await e.EntradaAsync(x.T.Admin, pieza, x.T.Almacen, 1m, 400m)).EsCorrecto);
        Assert.Equal(HttpStatusCode.Created, (await EntregarAsync(x, v1.Lineas[0], 2m)).Estado);
        Assert.Equal(("enProceso", false), await OrdenAsync(x));

        // Indicador equivocado: 409; el complementario nace vacío y enciende el indicador; otro mientras hay borrador: 409.
        var principal = await CrearAsync(x, complementario: false);
        Assert.Equal((HttpStatusCode.Conflict, "tal.presupuesto.estado_no_valido"), (principal.Estado, principal.Codigo));
        var c2 = await CrearAsync(x, complementario: true);
        Assert.True(c2.Estado == HttpStatusCode.Created, c2.Texto);
        Assert.True(c2.Cuerpo.GetProperty("esComplementario").GetBoolean());
        Assert.Equal(0, c2.Cuerpo.GetProperty("lineas").GetArrayLength());
        Assert.Equal(("enProceso", true), await OrdenAsync(x));
        var otro = await CrearAsync(x, complementario: true);
        Assert.Equal((HttpStatusCode.Conflict, "tal.presupuesto.borrador_abierto"), (otro.Estado, otro.Codigo));

        // Se envía sin cambiar el estado de la orden (no regresa a «presupuestada»).
        var v2 = await LlenarYEnviarAsync(x, 2, ("refaccion", extra, 1m), ("manoObra", servicio, 1m));
        Assert.Equal(("enProceso", true), await OrdenAsync(x));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.presupuestada' AND JSON_EXTRACT(cuerpo, '$.presupuesto.esComplementario') = true"));

        // AC-TAL-17: su refacción no se surte antes de autorizarse, ni se reserva.
        var antesDeAutorizar = await EntregarAsync(x, v2.Lineas[0], 1m);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-003"), (antesDeAutorizar.Estado, antesDeAutorizar.Codigo));
        Assert.Equal(0, await e.ContarAsync("inv_reserva", $"origen_linea_id = UUID_TO_BIN('{v2.Lineas[0]}')"));

        // Un complementario nuevo reemplaza al enviado sin respuesta y se lleva sus líneas; la firma de la versión 2 ya no sirve.
        var c3 = await CrearAsync(x, complementario: true);
        Assert.True(c3.Estado == HttpStatusCode.Created, c3.Texto);
        Assert.Equal(2, c3.Cuerpo.GetProperty("lineas").GetArrayLength());
        Assert.Equal(1, await e.ContarAsync("tal_presupuesto", "version_numero = 2 AND estado = 'reemplazado'"));
        var v3 = await LlenarYEnviarAsync(x, 3);
        Assert.Equal(v2.Lineas.Order(), v3.Lineas.Order());
        var vieja = await DecidirAsync(x, v2, "parcial", [v2.Lineas[0]], [v2.Lineas[1]]);
        Assert.Equal((HttpStatusCode.Conflict, "tal.presupuesto.version_no_vigente"), (vieja.Estado, vieja.Codigo));

        // CP-TAL-59: autoriza la pieza y rechaza la mano de obra; la orden sigue en proceso, se apaga el indicador, la pieza se reserva sin salida y la mano de obra queda como recomendación.
        var salidas = await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'");
        var pieza3 = v3.Lineas.Single(l => l == v2.Lineas[0]);
        var mo3 = v3.Lineas.Single(l => l == v2.Lineas[1]);
        var parcial = await DecidirAsync(x, v3, "parcial", [pieza3], [mo3]);
        Assert.True(parcial.Estado == HttpStatusCode.Created, parcial.Texto);
        Assert.Equal("enProceso", parcial.Propiedad("ordenEstado"));
        Assert.Equal(1m, Linea(parcial, pieza3).GetProperty("reservada").GetDecimal());
        Assert.Equal(("enProceso", false), await OrdenAsync(x));
        Assert.Equal(salidas, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
        Assert.Equal(1, await e.ContarAsync("tal_hallazgo", "clase = 'recomendacion' AND origen = 'rechazo'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "estado_nuevo = 'presupuestada'")); // solo el principal
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.orden.autorizada' AND JSON_EXTRACT(cuerpo, '$.esComplementario') = true"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_002_corregir_rechaza_sin_consumo_libera_solo_su_reserva_y_al_volver_a_autorizar_reserva_el_total_con_lo_no_requerido_en_cero()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var p = await e.ProductoAsync(x.T, "TAL-COR-P", 812.37m, existencia: 10m, costo: 400m);
        var q = await e.ProductoAsync(x.T, "TAL-COR-Q", 143.29m, existencia: 5m, costo: 70m);
        var s = await e.ProductoAsync(x.T, "TAL-COR-MO", 318.47m, tipo: "servicio");
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(x, complementario: false)).Estado);
        var v1 = await LlenarYEnviarAsync(x, 1, ("refaccion", p, 3m), ("refaccion", q, 2m), ("manoObra", s, 1m));
        var (lp, lq, ls) = (v1.Lineas[0], v1.Lineas[1], v1.Lineas[2]);
        var primera = await DecidirAsync(x, v1, "total", v1.Lineas, []);
        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);
        await AsignarAsync(x);

        // P: entregada 1 y devuelta 1 que ya no hacía falta (consumo neto 0, no requerida 1). Q: 2 autorizadas y 1 entregada (consumo neto 1; su reserva sigue activa con 1).
        var entregaP = await EntregarAsync(x, lp, 1m);
        Assert.True(entregaP.Estado == HttpStatusCode.Created, entregaP.Texto);
        var devuelta = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/lineas/{lp}/devoluciones", x.Almacenista,
            new { devolucionId = EscenarioTaller.NuevoId(), entregaOriginalId = entregaP.Propiedad("entregaId"), cantidad = 1m, motivo = "sobrante", condicion = "vendible", reponer = false, tecnicoId = x.TecnicoId },
            EscenarioTaller.NuevoId());
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        Assert.Equal(HttpStatusCode.Created, (await EntregarAsync(x, lq, 1m)).Estado);
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{lp}') AND cantidad_consumida = 0 AND cantidad_no_requerida = 1"));

        // Validaciones: sin motivo, otra autorización que no es de la versión, y Q con consumo (422 con la línea); nada se guarda.
        var sinMotivo = await DecidirAsync(x, v1, "parcial", [lq, ls], [lp], corrige: Id(primera), motivo: " ");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (sinMotivo.Estado, sinMotivo.Codigo));
        var ajena = await DecidirAsync(x, v1, "parcial", [lq, ls], [lp], corrige: EscenarioTaller.NuevoId());
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (ajena.Estado, ajena.Codigo));
        var conConsumo = await DecidirAsync(x, v1, "parcial", [ls], [lp, lq], corrige: Id(primera));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.autorizacion.linea_con_trabajo"), (conConsumo.Estado, conConsumo.Codigo));
        Assert.Equal(lq, Assert.Single(conConsumo.Cuerpo.GetProperty("lineas").EnumerateArray()).GetString());
        Assert.Equal(1, await e.ContarAsync("tal_autorizacion"));

        // Se rechaza P: autorizada y no requerida a cero, su reserva liberada; la de Q sigue activa. Deja su recomendación.
        Assert.Equal(1m, await e.ConsultarEscalarAsync<decimal>($"SELECT cantidad - cantidad_consumida FROM inv_reserva WHERE origen_linea_id = UUID_TO_BIN('{lq}')"));
        var rechazoP = await DecidirAsync(x, v1, "parcial", [lq, ls], [lp], corrige: Id(primera));
        Assert.True(rechazoP.Estado == HttpStatusCode.Created, rechazoP.Texto);
        Assert.Equal(Id(primera), rechazoP.Cuerpo.GetProperty("autorizacion").GetProperty("corrigeId").GetString());
        Assert.Equal(("rechazada", 0m, 0m), (Linea(rechazoP, lp).GetProperty("estado").GetString(), Linea(rechazoP, lp).GetProperty("autorizada").GetDecimal(), Linea(rechazoP, lp).GetProperty("noRequerida").GetDecimal()));
        Assert.Equal(1, await e.ContarAsync("inv_reserva", $"origen_linea_id = UUID_TO_BIN('{lp}') AND estado = 'liberada'"));
        Assert.Equal(1, await e.ContarAsync("inv_reserva", $"origen_linea_id = UUID_TO_BIN('{lq}') AND estado = 'activa'"));
        Assert.Equal(1m, await e.ConsultarEscalarAsync<decimal>($"SELECT cantidad - cantidad_consumida FROM inv_reserva WHERE origen_linea_id = UUID_TO_BIN('{lq}')"));
        Assert.Equal(1, await e.ContarAsync("tal_hallazgo", "clase = 'recomendacion' AND origen = 'rechazo'"));
        Assert.Equal(1, await e.ContarAsync("tal_presupuesto", "version_numero = 1 AND estado = 'autorizado'"));

        // La ya corregida no se vuelve a corregir: la vigente es la última.
        var yaCorregida = await DecidirAsync(x, v1, "total", v1.Lineas, [], corrige: Id(primera));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (yaCorregida.Estado, yaCorregida.Codigo));

        // Vuelve a autorizarse P: autorizada 3, no requerida 0 y reservadas 3, no 2 (objetivo = 1 consumido de la reserva + 3 pendientes). Su recomendación vuelve a «necesario».
        var otraVez = await DecidirAsync(x, v1, "total", v1.Lineas, [], corrige: Id(rechazoP));
        Assert.True(otraVez.Estado == HttpStatusCode.Created, otraVez.Texto);
        var lineaP = Linea(otraVez, lp);
        Assert.Equal(("autorizada", 3m, 0m, 3m, 0m), (lineaP.GetProperty("estado").GetString(), lineaP.GetProperty("autorizada").GetDecimal(), lineaP.GetProperty("noRequerida").GetDecimal(),
            lineaP.GetProperty("reservada").GetDecimal(), lineaP.GetProperty("porSurtir").GetDecimal()));
        Assert.Equal(1, await e.ContarAsync("inv_reserva", $"origen_linea_id = UUID_TO_BIN('{lp}') AND estado = 'activa' AND cantidad - cantidad_consumida = 3"));
        Assert.Equal(1, await e.ContarAsync("tal_hallazgo", "clase = 'necesario' AND origen = 'rechazo'"));
        Assert.Equal(3, await e.ContarAsync("tal_autorizacion"));
        Assert.Equal(2, await e.ContarAsync("tal_autorizacion", "corrige_id IS NOT NULL AND motivo_correccion = 'El cliente cambió de opinión'"));
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'tal_autorizacion' AND accion = 'corregir'"));
        Assert.Equal(2, await e.ContarAsync("tal_orden_evento", "accion = 'autorizacion_corregida'"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", $"tipo = 'tal.orden.autorizada' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.autorizacion.corrigeId')) IN ('{Id(primera)}', '{Id(rechazoP)}')"));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden' AND origen_tipo <> 'tal.entrega_refaccion'"));

        // Vuelve a rechazarse P: la misma recomendación, sin nacer otra, y su reserva otra vez liberada.
        var otroRechazo = await DecidirAsync(x, v1, "parcial", [lq, ls], [lp], corrige: Id(otraVez));
        Assert.True(otroRechazo.Estado == HttpStatusCode.Created, otroRechazo.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_hallazgo"));
        Assert.Equal(1, await e.ContarAsync("tal_hallazgo", "clase = 'recomendacion' AND origen = 'rechazo'"));
        Assert.Equal(0, await e.ContarAsync("inv_reserva", $"origen_linea_id = UUID_TO_BIN('{lp}') AND estado = 'activa'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_002_dos_correcciones_a_la_vez_dejan_una_y_un_identificador_de_otra_orden_es_409()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var s = await e.ProductoAsync(x.T, "TAL-DOS-S", 2417.63m, tipo: "servicio");
        var m = await e.ProductoAsync(x.T, "TAL-DOS-M", 318.47m, tipo: "servicio");
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(x, complementario: false)).Estado);
        var v1 = await LlenarYEnviarAsync(x, 1, ("manoObra", s, 1m), ("manoObra", m, 1m));
        var primera = await DecidirAsync(x, v1, "total", v1.Lineas, []);
        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);

        var version = await VersionAsync(x);
        var dos = await Task.WhenAll(
            DecidirAsync(x, v1, "parcial", [v1.Lineas[0]], [v1.Lineas[1]], corrige: Id(primera), ordenVersion: version),
            DecidirAsync(x, v1, "parcial", [v1.Lineas[1]], [v1.Lineas[0]], corrige: Id(primera), ordenVersion: version));
        Assert.Single(dos, r => r.Estado == HttpStatusCode.Created);
        var perdedora = Assert.Single(dos, r => r.Estado == HttpStatusCode.Conflict);
        Assert.Equal("core.version_obsoleta", perdedora.Codigo);
        Assert.Equal(2, await e.ContarAsync("tal_autorizacion"));
        Assert.Equal(1, await e.ContarAsync("tal_hallazgo"));

        // El identificador de una autorización de esta orden, reutilizado en otra: 409 sin datos ajenos y nada guardado.
        var (_, unidad2) = await x.M.OtraUnidadAsync("ECO-409");
        var segunda = x with { Orden = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad2))).Propiedad("id")! };
        var recepcion = await e.PublicarAsync($"{Orden(segunda)}/recepcion/aceptacion", x.M.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(segunda) });
        Assert.True(recepcion.Estado == HttpStatusCode.OK, recepcion.Texto);
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(segunda, complementario: false)).Estado);
        var v2 = await LlenarYEnviarAsync(segunda, 1, ("manoObra", m, 1m));
        var repetida = await DecidirAsync(segunda, v2, "total", v2.Lineas, [], id: Id(primera));
        Assert.Equal((HttpStatusCode.Conflict, "tal.autorizacion.ya_registrada"), (repetida.Estado, repetida.Codigo));
        Assert.DoesNotContain("2417.63", repetida.Texto, StringComparison.Ordinal);
        Assert.Equal(2, await e.ContarAsync("tal_autorizacion"));
        Assert.Equal("presupuestada", (await OrdenAsync(segunda)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_002_corregir_sin_importes_para_quien_no_los_ve_idempotente_y_nunca_deja_la_orden_sin_lineas_autorizadas()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var s = await e.ProductoAsync(x.T, "TAL-COR-S", 2417.63m, tipo: "servicio");
        var m = await e.ProductoAsync(x.T, "TAL-COR-M", 318.47m, tipo: "servicio");
        Assert.Equal(HttpStatusCode.Created, (await CrearAsync(x, complementario: false)).Estado);
        var v1 = await LlenarYEnviarAsync(x, 1, ("manoObra", s, 1m), ("manoObra", m, 1m));
        var primera = await DecidirAsync(x, v1, "total", v1.Lineas, []);
        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);

        // Versión de la orden vieja: 409; presencial sin firma: 422 BR-TAL-004.
        var vieja = await DecidirAsync(x, v1, "parcial", [v1.Lineas[0]], [v1.Lineas[1]], corrige: Id(primera), ordenVersion: await VersionAsync(x) - 1);
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (vieja.Estado, vieja.Codigo));
        var sinFirma = await DecidirAsync(x, v1, "parcial", [v1.Lineas[0]], [v1.Lineas[1]], corrige: Id(primera), medio: "presencial");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-004"), (sinFirma.Estado, sinFirma.Codigo));

        // Quien no ve importes corrige sin que viaje el total; la misma clave da la misma respuesta y otra clave con el mismo identificador, 409.
        var id = EscenarioTaller.NuevoId();
        var clave = EscenarioTaller.NuevoId();
        var version = await VersionAsync(x);
        var corregida = await DecidirAsync(x, v1, "parcial", [v1.Lineas[0]], [v1.Lineas[1]], corrige: Id(primera), token: x.SinImportes, id: id, clave: clave, ordenVersion: version);
        Assert.True(corregida.Estado == HttpStatusCode.Created, corregida.Texto);
        Assert.False(corregida.Cuerpo.TryGetProperty("totalAutorizado", out _));
        Assert.DoesNotContain("2417.63", corregida.Texto, StringComparison.Ordinal);
        Assert.Equal(1, await e.ContarAsync("tal_autorizacion", "corrige_id IS NOT NULL AND total_autorizado = 2417.63"));
        var repetida = await DecidirAsync(x, v1, "parcial", [v1.Lineas[0]], [v1.Lineas[1]], corrige: Id(primera), token: x.SinImportes, id: id, clave: clave, ordenVersion: version);
        Assert.Equal(corregida.Texto, repetida.Texto);
        var otraClave = await DecidirAsync(x, v1, "parcial", [v1.Lineas[0]], [v1.Lineas[1]], corrige: Id(primera), token: x.SinImportes, id: id);
        Assert.Equal((HttpStatusCode.Conflict, "tal.autorizacion.ya_registrada"), (otraClave.Estado, otraClave.Codigo));
        Assert.DoesNotContain("2417.63", otraClave.Texto, StringComparison.Ordinal);

        // Rechazar también la que queda dejaría la orden sin nada autorizado: 422; lo que corresponde es cancelar.
        var todo = await DecidirAsync(x, v1, "rechazo", [], v1.Lineas, corrige: id);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.autorizacion.sin_lineas"), (todo.Estado, todo.Codigo));
        Assert.Equal(2, await e.ContarAsync("tal_autorizacion"));
        Assert.Equal("autorizada", (await OrdenAsync(x)).Estado);
    }
}
