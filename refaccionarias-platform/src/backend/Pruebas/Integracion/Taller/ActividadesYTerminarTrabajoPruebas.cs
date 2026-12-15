using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-530 (OC-15; SPEC-TAL-003 §6.1 puntos 2, 4, 7 y 8; SPEC-TAL-002 «Corregir»): actividades con sus tramos (hora del servidor, la del escenario: L25), una actividad corriendo por técnico (N5),
/// alcance del mecánico, incidencias, corregir un tramo, reasignar, cancelar una línea de mano de obra y terminar el trabajo con todas sus faltas juntas. Por HTTP; literales del contrato escritos
/// aquí (L4); datos ficticios; la tarea periódica de TAL apagada.
/// </summary>
public sealed class ActividadesYTerminarTrabajoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    internal sealed record Marco(EscenarioDeSesion E, Tienda T, MundoDeTaller M, string Jefe, string Orden, string TecnicoId, string Mecanico, string OtroTecnicoId, string OtroMecanico, string Bahia);

    internal static readonly string[] PermisosDelJefe =
    [
        .. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.presupuesto.registrar_autorizacion", "tal.importe.consultar", "tal.refaccion.solicitar", "tal.refaccion.entregar",
        "tal.actividad.registrar",
    ];

    internal static readonly string[] PermisosDelMecanico = ["tal.orden.consultar", "tal.actividad.registrar"];

    private static readonly DateTimeOffset Diez = new(2026, 11, 30, 13, 0, 0, TimeSpan.Zero); // una hora después del reloj del escenario: los tokens duran 600 min

    internal static string Orden(Marco x, string? orden = null) => $"{EscenarioTaller.Ruta}/{orden ?? x.Orden}";

    internal static string Act(Marco x, string act, string accion, string? orden = null) => $"{Orden(x, orden)}/actividades/{act}/{accion}";

    /// <summary>Anfitrión de <see cref="EscenarioTaller"/> (tarea periódica apagada) con la barrera de <paramref name="falla"/> en la lectura de la orden.</summary>
    private async Task<Marco> MarcoAsync(FallaDeTaller? falla = null)
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, falla ?? new FallaDeTaller());
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", PermisosDelJefe);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", PermisosDelMecanico);
        var (otro, _) = await e.CrearUsuarioConRolAsync("mecanico2", PermisosDelMecanico);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Motor" });
        var tecnico2 = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = otro.Id, especialidades = "Frenos" });
        var bahia = await e.PublicarAsync("/api/v1/tal/bahias", m.Asesor, new { codigo = "B7", nombre = "Bahía B7" });
        Assert.True(bahia.Estado == HttpStatusCode.Created, bahia.Texto);
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Marco(e, t, m, jefe, orden, tecnico.Propiedad("id")!, await e.TokenDeAsync("mecanico"), tecnico2.Propiedad("id")!, await e.TokenDeAsync("mecanico2"), bahia.Propiedad("id")!);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        await AceptarAsync(x, orden);
        return x;
    }

    internal static async Task AceptarAsync(Marco x, string orden)
    {
        var motivo = await x.E.PublicarAsync($"{Orden(x, orden)}/recepcion/aceptacion", x.M.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(x, orden) });
        Assert.True(motivo.Estado == HttpStatusCode.OK, motivo.Texto);
    }

    internal static async Task<int> VersionAsync(Marco x, string? orden = null) => (await x.E.ObtenerAsync(Orden(x, orden), x.M.Asesor)).Cuerpo.GetProperty("version").GetInt32();

    internal static async Task<string> EstadoAsync(Marco x, string? orden = null) => (await x.E.ObtenerAsync(Orden(x, orden), x.M.Asesor)).Propiedad("estado")!;

    internal sealed record Autorizada(string[] Lineas, int Version, string Huella, string AutorizacionId);

    /// <summary>Presupuesta, envía y autoriza todo; asigna al técnico como responsable con bahía.</summary>
    internal static async Task<Autorizada> AutorizadaAsync(Marco x, string? orden, params (string Tipo, string Concepto, decimal Cantidad)[] lineas)
    {
        var o = Orden(x, orden);
        var crear = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{o}/presupuestos", x.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionAsync(x, orden) }, EscenarioTaller.NuevoId());
        Assert.True(crear.Estado == HttpStatusCode.Created, crear.Texto);
        var version = crear.Cuerpo.GetProperty("version").GetInt32();
        foreach (var (tipo, concepto, cantidad) in lineas)
        {
            var l = await x.E.ConClaveAsync(
                HttpMethod.Post, $"{o}/lineas", x.Jefe, new { lineaId = EscenarioTaller.NuevoId(), tipo, conceptoId = concepto, cantidad, version = await VersionAsync(x, orden) }, EscenarioTaller.NuevoId());
            Assert.True(l.Estado == HttpStatusCode.Created, l.Texto);
        }

        var borrador = await x.E.ObtenerAsync($"{o}/presupuestos/{version}", x.Jefe);
        var enviado = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{o}/presupuestos/{version}/enviar", x.Jefe, new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await VersionAsync(x, orden) },
            EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        string[] ids = [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)];
        var autorizada = await DecidirAsync(x, orden, version, enviado.Propiedad("huella")!, "total", ids, []);
        Assert.True(autorizada.Estado == HttpStatusCode.Created, autorizada.Texto);
        var asignada = await AsignarAsync(x, orden, x.TecnicoId);
        Assert.True(asignada.Estado == HttpStatusCode.Created, asignada.Texto);
        return new Autorizada(ids, version, enviado.Propiedad("huella")!, autorizada.Cuerpo.GetProperty("autorizacion").GetProperty("id").GetString()!);
    }

    internal static async Task<RespuestaHttp> DecidirAsync(Marco x, string? orden, int version, string huella, string resultado, string[] autorizadas, string[] rechazadas, string? corrige = null) =>
        await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x, orden)}/autorizaciones", x.Jefe,
            new
            {
                autorizacionId = EscenarioTaller.NuevoId(),
                presupuestoVersion = version,
                presupuestoHuella = huella,
                resultado,
                lineasAutorizadas = autorizadas,
                lineasRechazadas = rechazadas,
                autorizo = "Chofer Ficticio",
                medio = "telefono",
                observaciones = "Por llamada",
                corrigeId = corrige,
                motivoCorreccion = corrige is null ? null : "El cliente cambió de opinión",
                version = await VersionAsync(x, orden),
            }, EscenarioTaller.NuevoId());

    internal static async Task<RespuestaHttp> AsignarAsync(Marco x, string? orden, string tecnico, string papel = "responsable", string? motivo = null, int? version = null) =>
        await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x, orden)}/asignaciones", x.M.Asesor,
            new { asignacionId = EscenarioTaller.NuevoId(), papel, tecnicoId = tecnico, bahiaId = x.Bahia, motivoCambio = motivo, version = version ?? await VersionAsync(x, orden) }, EscenarioTaller.NuevoId());

    internal static Task<RespuestaHttp> CrearActividadAsync(Marco x, string tecnico, string? linea = null, string clase = "trabajo", string? orden = null, string? id = null, string? token = null) =>
        x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x, orden)}/actividades", token ?? x.Jefe,
            new { actividadId = id ?? EscenarioTaller.NuevoId(), clase, lineaId = linea, descripcion = "Cambio de balatas delanteras", tecnicoId = tecnico, tiempoEstimadoMin = 75 }, EscenarioTaller.NuevoId());

    internal static Task<RespuestaHttp> AccionAsync(Marco x, string act, string accion, object? cuerpo = null, string? token = null, string? orden = null, string? clave = null) =>
        x.E.ConClaveAsync(HttpMethod.Post, Act(x, act, accion, orden), token ?? x.Mecanico, cuerpo ?? new { }, clave ?? EscenarioTaller.NuevoId());

    internal static string Id(RespuestaHttp r) => r.Cuerpo.GetProperty("actividad").GetProperty("id").GetString()!;

    private static string EstadoDe(RespuestaHttp r) => r.Cuerpo.GetProperty("actividad").GetProperty("estado").GetString()!;

    private static int Minutos(RespuestaHttp r) => r.Cuerpo.GetProperty("actividad").GetProperty("minutosReales").GetInt32();

    private static Task<RespuestaHttp> TerminarTrabajoAsync(Marco x, int version, string? token = null) =>
        x.E.ConClaveAsync(HttpMethod.Post, $"{Orden(x)}/terminar-trabajo", token ?? x.Jefe, new { version }, EscenarioTaller.NuevoId());

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_003_10_acciones_de_la_orden_solo_con_el_estado_y_el_permiso_que_admite_cada_ruta()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var completo = await e.UsuarioConLimitesAsync("completo", [.. PermisosDelJefe, "tal.refaccion.devolver"]);
        var mirador = await e.UsuarioConLimitesAsync("mirador", ["tal.orden.consultar", "tal.orden.consultar_todas"]);
        Assert.Equal(HttpStatusCode.Created, (await AsignarAsync(x, null, x.TecnicoId)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await AsignarAsync(x, null, x.OtroTecnicoId, "apoyo")).Estado);

        string[] deEsteCorte =
        [
            "solicitarSurtido", "entregarRefaccion", "devolverRefaccion", "ajustarRequerido", "sustituir", "completarReservas", "registrarActividad", "cancelarLinea", "terminarTrabajo",
        ];
        const string Surtido = "ajustarRequerido,cancelarLinea,completarReservas,devolverRefaccion,entregarRefaccion,registrarActividad,solicitarSurtido,sustituir";
        const string SurtidoEnProceso = "ajustarRequerido,cancelarLinea,completarReservas,devolverRefaccion,entregarRefaccion,registrarActividad,solicitarSurtido,sustituir,terminarTrabajo";

        async Task<string> AccionesAsync(string token)
        {
            var r = await e.ObtenerAsync(Orden(x), token);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            return string.Join(',', r.Cuerpo.GetProperty("acciones").EnumerateArray().Select(a => a.GetString()!).Where(deEsteCorte.Contains).Order(StringComparer.Ordinal));
        }

        // estado, jefe con todo, responsable, apoyo
        (string Estado, string Jefe, string Responsable, string Apoyo)[] tabla =
        [
            ("recibida", "", "", ""),
            ("en_diagnostico", "registrarActividad", "registrarActividad", "registrarActividad"),
            ("presupuestada", "", "", ""),
            ("rechazada", "", "", ""),
            ("autorizada", Surtido, "registrarActividad", "registrarActividad"),
            ("en_espera_refaccion", Surtido, "registrarActividad", "registrarActividad"),
            ("en_proceso", SurtidoEnProceso, "registrarActividad,terminarTrabajo", "registrarActividad"),
            ("en_control_calidad", "devolverRefaccion", "", ""),
            ("terminada", "", "", ""),
            ("lista_entrega", "", "", ""),
            ("entregada", "", "", ""),
            ("cancelada", "", "", ""),
        ];
        foreach (var fila in tabla)
        {
            // Las restricciones ck_tal_orden_* exigen la fecha de los dos estados finales.
            await e.EjecutarAsync(
                $"UPDATE tal_orden SET estado = '{fila.Estado}', entregada_en = {(fila.Estado == "entregada" ? "NOW(3)" : "NULL")}, cancelada_en = {(fila.Estado == "cancelada" ? "NOW(3)" : "NULL")} "
                + $"WHERE id = UUID_TO_BIN('{x.Orden}')");
            Assert.Equal(
                (fila.Estado, fila.Jefe, fila.Responsable, fila.Apoyo, ""),
                (fila.Estado, await AccionesAsync(completo), await AccionesAsync(x.Mecanico), await AccionesAsync(x.OtroMecanico), await AccionesAsync(mirador)));
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_003_6_1_punto_8_tramos_con_la_hora_del_servidor_linea_realizada_incidencia_y_terminar_el_trabajo_con_todas_las_faltas()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-ACT-BAL", 2417.63m, existencia: 2m, costo: 1311.29m);
        var servicio = await e.ProductoAsync(x.T, "TAL-ACT-MO", 1873.41m, tipo: "servicio");
        var a = await AutorizadaAsync(x, null, ("refaccion", pieza, 1m), ("manoObra", servicio, 1m));
        var (refaccion, manoObra) = (a.Lineas[0], a.Lineas[1]);
        Assert.Equal("autorizada", await EstadoAsync(x));

        // Una línea no autorizada no se liga; el mecánico no crea un trabajo (exige además administrar asignaciones).
        Assert.Equal("BR-TAL-003", (await CrearActividadAsync(x, x.TecnicoId, linea: Guid.CreateVersion7().ToString())).Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, (await CrearActividadAsync(x, x.TecnicoId, manoObra, token: x.Mecanico)).Estado);
        var id = EscenarioTaller.NuevoId();
        var creada = await CrearActividadAsync(x, x.TecnicoId, manoObra, id: id);
        Assert.True(creada.Estado == HttpStatusCode.Created, creada.Texto);
        Assert.Equal("pendiente", EstadoDe(creada));
        var repetida = await CrearActividadAsync(x, x.TecnicoId, manoObra, id: id);
        Assert.Equal((HttpStatusCode.Conflict, "tal.actividad.ya_registrada"), (repetida.Estado, repetida.Codigo));

        // Mis trabajos: la suya, con la refacción pendiente de su orden, sin precios (L42: decimales distintivos).
        var mias = await e.ObtenerAsync("/api/v1/tal/mis-actividades", x.Mecanico);
        Assert.True(mias.Estado == HttpStatusCode.OK, mias.Texto);
        Assert.Equal(1, mias.Cuerpo.GetProperty("datos")[0].GetProperty("refaccionesPendientes").GetInt32());
        Assert.DoesNotContain("2417.63", mias.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("1873.41", mias.Texto, StringComparison.Ordinal);
        Assert.Empty((await e.ObtenerAsync("/api/v1/tal/mis-actividades", x.OtroMecanico)).Cuerpo.GetProperty("datos").EnumerateArray());

        // Antes de nada, terminar el trabajo devuelve todas las faltas juntas.
        var temprano = await TerminarTrabajoAsync(x, await VersionAsync(x));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.orden.trabajo_incompleto"), (temprano.Estado, temprano.Codigo));
        Assert.Equal(
            ["actividades-abiertas", "mano-obra-sin-realizar", "refaccion-pendiente"],
            temprano.Cuerpo.GetProperty("detalle").EnumerateArray().Select(d => d.GetProperty("condicion").GetString()));

        // 10:00 inicia (fila 9: a en proceso), 10:40 pausa, 11:00 reanuda, 11:50 termina: 40 + 50 = 90 minutos.
        e.Reloj.Ahora = Diez;
        var inicio = await AccionAsync(x, id, "iniciar");
        Assert.True(inicio.Estado == HttpStatusCode.OK, inicio.Texto);
        Assert.Equal(("enCurso", "enProceso"), (EstadoDe(inicio), inicio.Propiedad("estadoOrden")));
        Assert.Equal(Diez, inicio.Cuerpo.GetProperty("actividad").GetProperty("tramoAbiertoDesde").GetDateTimeOffset());
        Assert.Equal("tal.actividad.transicion_invalida", (await AccionAsync(x, id, "iniciar")).Codigo);
        Assert.Equal("core.datos_invalidos", (await AccionAsync(x, id, "pausar", new { motivo = " " })).Codigo);
        e.Reloj.Ahora = Diez.AddMinutes(40);
        var pausa = await AccionAsync(x, id, "pausar", new { motivo = "Espera de herramienta" });
        Assert.Equal(("pausada", 40), (EstadoDe(pausa), Minutos(pausa)));
        e.Reloj.Ahora = Diez.AddMinutes(60);
        Assert.Equal("enCurso", EstadoDe(await AccionAsync(x, id, "iniciar")));
        e.Reloj.Ahora = Diez.AddMinutes(110);
        Assert.Equal("core.datos_invalidos", (await AccionAsync(x, id, "terminar", new { observaciones = "Listo" })).Codigo); // lineaRealizada obligatorio con mano de obra
        var foto = await EscenarioTaller.ArchivoAsync(e, Path.Combine(Path.GetTempPath(), "it530-" + x.Orden), "tal_orden_ingreso", x.Orden);
        Assert.Equal("tal.archivo.no_valido", (await AccionAsync(x, id, "terminar", new { lineaRealizada = true, archivoIds = new[] { foto } })).Codigo);
        var terminada = await AccionAsync(x, id, "terminar", new { observaciones = "Listo", lineaRealizada = true });
        Assert.True(terminada.Estado == HttpStatusCode.OK, terminada.Texto);
        Assert.Equal(("terminada", 90, 2), (EstadoDe(terminada), Minutos(terminada), terminada.Cuerpo.GetProperty("actividad").GetProperty("tramos").GetArrayLength()));
        Assert.Equal(("realizada", 1m), (await e.ConsultarEscalarAsync<string>($"SELECT estado FROM tal_orden_linea WHERE id = UUID_TO_BIN('{manoObra}')"),
            await e.ConsultarEscalarAsync<decimal>($"SELECT cantidad_consumida FROM tal_orden_linea WHERE id = UUID_TO_BIN('{manoObra}')")));

        // Incidencia del mecánico: nace terminada, con cero minutos, y no cuenta para terminar.
        var incidencia = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/incidencias", x.Mecanico, new { actividadId = EscenarioTaller.NuevoId(), descripcion = "Tornillo barrido en la mordaza" }, EscenarioTaller.NuevoId());
        Assert.True(incidencia.Estado == HttpStatusCode.Created, incidencia.Texto);
        Assert.Equal(("terminada", 0, "incidencia"), (EstadoDe(incidencia), Minutos(incidencia), incidencia.Cuerpo.GetProperty("actividad").GetProperty("clase").GetString()));

        // Solo falta la refacción: el responsable no la tiene entregada.
        var falta = await TerminarTrabajoAsync(x, await VersionAsync(x), x.Mecanico);
        Assert.Equal(["refaccion-pendiente"], falta.Cuerpo.GetProperty("detalle").EnumerateArray().Select(d => d.GetProperty("condicion").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, (await TerminarTrabajoAsync(x, await VersionAsync(x), x.OtroMecanico)).Estado); // sin asignación, la orden no existe para él
        var entrega = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x)}/lineas/{refaccion}/entregas", x.Jefe, new { entregaId = EscenarioTaller.NuevoId(), cantidad = 1m, tecnicoId = x.TecnicoId }, EscenarioTaller.NuevoId());
        Assert.True(entrega.Estado == HttpStatusCode.Created, entrega.Texto);
        Assert.Equal("core.version_obsoleta", (await TerminarTrabajoAsync(x, 1)).Codigo);
        var listo = await TerminarTrabajoAsync(x, await VersionAsync(x), x.Mecanico);
        Assert.True(listo.Estado == HttpStatusCode.OK, listo.Texto);
        Assert.Equal("enControlCalidad", listo.Propiedad("estadoOrden"));
        Assert.Equal("realizada", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM tal_orden_linea WHERE id = UUID_TO_BIN('{refaccion}')"));
        Assert.Equal("tal.orden.estado_no_admitido", (await TerminarTrabajoAsync(x, await VersionAsync(x))).Codigo);

        // Eventos en la misma transacción, sin importes; renglones de la orden.
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.actividad.registrada' AND JSON_EXTRACT(cuerpo, '$.actividad.clase') = 'trabajo'"));
        Assert.Equal(4, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.actividad.actualizada'"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'tal.actividad.%' AND (JSON_REMOVE(cuerpo, '$.filas') LIKE '%2417.63%' OR JSON_REMOVE(cuerpo, '$.filas') LIKE '%1873.41%' OR JSON_REMOVE(cuerpo, '$.filas') LIKE '%1311.29%')"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'terminar_trabajo' AND estado_nuevo = 'en_control_calidad'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'iniciar_trabajo' AND estado_nuevo = 'en_proceso'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_003_N5_un_tecnico_tiene_una_sola_actividad_corriendo_y_el_mecanico_solo_actua_en_las_suyas()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var servicio = await e.ProductoAsync(x.T, "TAL-N5-MO", 1873.41m, tipo: "servicio");
        _ = await AutorizadaAsync(x, null, ("manoObra", servicio, 1m));
        var (_, unidad2) = await x.M.OtraUnidadAsync("ECO-2");
        var orden2 = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad2))).Propiedad("id")!;
        await AceptarAsync(x, orden2);
        _ = await AutorizadaAsync(x, orden2, ("manoObra", servicio, 1m));
        var a1 = Id(await CrearActividadAsync(x, x.TecnicoId));
        var a2 = Id(await CrearActividadAsync(x, x.TecnicoId, orden: orden2));
        e.Reloj.Ahora = Diez;

        // Sin responsable con bahía no se inicia un trabajo; el diagnóstico de otro técnico sin asignación, tampoco se crea.
        Assert.Equal("tal.tecnico.no_asignado", (await CrearActividadAsync(x, x.OtroTecnicoId, clase: "diagnostico")).Codigo);

        Assert.Equal(HttpStatusCode.OK, (await AccionAsync(x, a1, "iniciar")).Estado);
        var segunda = await AccionAsync(x, a2, "iniciar", orden: orden2);
        Assert.Equal((HttpStatusCode.Conflict, "tal.tecnico.con_actividad_en_curso"), (segunda.Estado, segunda.Codigo));
        Assert.Equal(a1, segunda.Propiedad("actividadId"));

        // La llave de la base: aunque se salte la validación, una segunda actividad en curso del mismo técnico no se guarda.
        var choque = await Assert.ThrowsAnyAsync<Exception>(() => e.EjecutarAsync($"UPDATE tal_actividad SET estado = 'en_curso' WHERE id = UUID_TO_BIN('{a2}')"));
        Assert.Contains("uq_tal_actividad_en_curso_tecnico", choque.Message, StringComparison.Ordinal);

        // «Mis trabajos» filtra con el estado del contrato (camelCase); el de la base no es un valor válido.
        var corriendo = await e.ObtenerAsync("/api/v1/tal/mis-actividades?estado=enCurso", x.Mecanico);
        Assert.Equal([a1], corriendo.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("id").GetString()));
        Assert.Equal("enCurso", corriendo.Cuerpo.GetProperty("datos")[0].GetProperty("estado").GetString());
        var crudo = await e.ObtenerAsync("/api/v1/tal/mis-actividades?estado=en_curso", x.Mecanico);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (crudo.Estado, crudo.Codigo));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.ObtenerAsync("/api/v1/tal/mis-actividades?estado=corriendo", x.Mecanico)).Estado);

        // Dos aparatos del mismo mecánico inician a la vez dos actividades distintas (dos órdenes, dos bloqueos de orden): una 200 y la otra 409 con la ganadora, nunca 500;
        // queda una sola en curso y un solo tramo abierto del técnico.
        Assert.Equal(HttpStatusCode.OK, (await AccionAsync(x, a1, "pausar", new { motivo = "Comida" })).Estado);
        for (var vuelta = 0; vuelta < 3; vuelta++)
        {
            var dos = await Task.WhenAll(AccionAsync(x, a1, "iniciar"), AccionAsync(x, a2, "iniciar", orden: orden2));
            Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], dos.Select(r => r.Estado).Order());
            var perdedora = dos.Single(r => r.Estado == HttpStatusCode.Conflict);
            var ganadora = dos.Single(r => r.Estado == HttpStatusCode.OK);
            Assert.Equal("tal.tecnico.con_actividad_en_curso", perdedora.Codigo);
            Assert.Equal(Id(ganadora), perdedora.Propiedad("actividadId"));
            Assert.Equal(1, await e.ContarAsync("tal_actividad", $"tecnico_id = UUID_TO_BIN('{x.TecnicoId}') AND estado = 'en_curso'"));
            Assert.Equal(1, await e.ContarAsync("tal_actividad_tramo", $"tecnico_id = UUID_TO_BIN('{x.TecnicoId}') AND fin IS NULL"));
            e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
            var g = Id(ganadora);
            Assert.Equal(HttpStatusCode.OK, (await AccionAsync(x, g, "pausar", new { motivo = "Vuelta" }, orden: g == a1 ? null : orden2)).Estado);
        }

        Assert.Equal(HttpStatusCode.OK, (await AccionAsync(x, a1, "iniciar")).Estado);
        Assert.Equal(HttpStatusCode.OK, (await AccionAsync(x, a2, "cancelar", new { motivo = "Se hará otro día" }, orden: orden2)).Estado);
        var a3 = Id(await CrearActividadAsync(x, x.TecnicoId, orden: orden2));

        // Alcance: otro mecánico asignado como apoyo ve la orden, pero no actúa en una actividad ajena (404); sin asignación, ni la orden.
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{Orden(x)}/actividades", x.OtroMecanico)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await AsignarAsync(x, null, x.OtroTecnicoId, papel: "apoyo")).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"{Orden(x)}/actividades", x.OtroMecanico)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await AccionAsync(x, a1, "pausar", new { motivo = "Ajeno" }, token: x.OtroMecanico)).Estado);

        // Reasignar al responsable con su actividad corriendo: 409; con la pendiente, pasa al nuevo técnico.
        var reasigna = await AsignarAsync(x, orden2, x.OtroTecnicoId, motivo: "Cambio de turno");
        Assert.True(reasigna.Estado == HttpStatusCode.Created, reasigna.Texto); // en la orden 2 solo queda la pendiente (la otra se canceló)
        Assert.Equal(x.OtroTecnicoId, (await e.ObtenerAsync($"{Orden(x, orden2)}/actividades", x.Jefe)).Cuerpo.GetProperty("elementos").EnumerateArray()
            .Single(a => a.GetProperty("id").GetString() == a3).GetProperty("tecnico").GetProperty("id").GetString());
        var bloqueada = await AsignarAsync(x, null, x.OtroTecnicoId, motivo: "Cambio de turno");
        Assert.Equal((HttpStatusCode.Conflict, "tal.asignacion.actividad_abierta"), (bloqueada.Estado, bloqueada.Codigo));

        // El técnico con actividad sin terminar no se desactiva.
        var tecnico = await e.ObtenerAsync($"/api/v1/tal/tecnicos?activo=true", x.M.Asesor);
        var version = tecnico.Cuerpo.GetProperty("datos").EnumerateArray().Single(t => t.GetProperty("id").GetString() == x.TecnicoId).GetProperty("version").GetInt32();
        Assert.Equal("tal.tecnico.con_trabajo_abierto", (await e.ReemplazarAsync($"/api/v1/tal/tecnicos/{x.TecnicoId}", x.M.Asesor, new { activo = false, version })).Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_003_6_1_punto_4_corregir_un_tramo_cancelar_mano_de_obra_y_corregir_la_autorizacion_con_actividad_iniciada()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var servicio = await e.ProductoAsync(x.T, "TAL-COR-MO", 1873.41m, tipo: "servicio");
        var otro = await e.ProductoAsync(x.T, "TAL-COR-MO2", 937.19m, tipo: "servicio");
        var tercero = await e.ProductoAsync(x.T, "TAL-COR-MO3", 412.77m, tipo: "servicio");
        var a = await AutorizadaAsync(x, null, ("manoObra", servicio, 1m), ("manoObra", otro, 1m), ("manoObra", tercero, 1m));
        var act = Id(await CrearActividadAsync(x, x.TecnicoId, a.Lineas[0]));
        e.Reloj.Ahora = Diez;
        _ = await AccionAsync(x, act, "iniciar");
        e.Reloj.Ahora = Diez.AddMinutes(20);
        var pausa = await AccionAsync(x, act, "pausar", new { motivo = "Comida" });
        var tramo = pausa.Cuerpo.GetProperty("actividad").GetProperty("tramos")[0];
        var tramoId = tramo.GetProperty("id").GetString()!;
        e.Reloj.Ahora = Diez.AddHours(3);

        // Corregir: solo el jefe; de 10:00 a 11:30 son 90 minutos; versión del tramo; sin futuro.
        string Corregir(string t) => $"{Act(x, act, "tramos")}/{t}/corregir";
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ConClaveAsync(HttpMethod.Post, Corregir(tramoId), x.Mecanico, new { inicio = Diez, fin = Diez.AddMinutes(90), motivo = "Olvidó pausar", version = 2 }, EscenarioTaller.NuevoId())).Estado);
        Assert.Equal("core.datos_invalidos", (await e.ConClaveAsync(HttpMethod.Post, Corregir(tramoId), x.Jefe, new { inicio = Diez, fin = Diez.AddHours(4), motivo = "Futuro", version = 2 }, EscenarioTaller.NuevoId())).Codigo);
        Assert.Equal("core.version_obsoleta", (await e.ConClaveAsync(HttpMethod.Post, Corregir(tramoId), x.Jefe, new { inicio = Diez, fin = Diez.AddMinutes(90), motivo = "Vieja", version = 1 }, EscenarioTaller.NuevoId())).Codigo);
        var corregido = await e.ConClaveAsync(HttpMethod.Post, Corregir(tramoId), x.Jefe, new { inicio = Diez, fin = Diez.AddMinutes(90), motivo = "Olvidó pausar", version = 2 }, EscenarioTaller.NuevoId());
        Assert.True(corregido.Estado == HttpStatusCode.OK, corregido.Texto);
        Assert.Equal(90, Minutos(corregido));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'tal_actividad_tramo' AND accion = 'corregir'"));

        // Otro tramo del mismo técnico que se encime: 422.
        var act2 = Id(await CrearActividadAsync(x, x.TecnicoId, a.Lineas[1]));
        e.Reloj.Ahora = Diez.AddHours(4);
        _ = await AccionAsync(x, act2, "iniciar");
        e.Reloj.Ahora = Diez.AddHours(5);
        var t2 = (await AccionAsync(x, act2, "pausar", new { motivo = "Fin de turno" })).Cuerpo.GetProperty("actividad").GetProperty("tramos")[0].GetProperty("id").GetString()!;
        var encimado = await e.ConClaveAsync(
            HttpMethod.Post, $"{Act(x, act2, "tramos")}/{t2}/corregir", x.Jefe, new { inicio = Diez.AddMinutes(80), fin = Diez.AddHours(5), motivo = "Ajuste", version = 2 }, EscenarioTaller.NuevoId());
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.actividad.tramo_traslapado"), (encimado.Estado, encimado.Codigo));

        // Corregir la autorización a rechazada con una actividad iniciada: 422 con la línea (SPEC-TAL-002 «Corregir»).
        var correccion = await DecidirAsync(x, null, a.Version, a.Huella, "parcial", [a.Lineas[1], a.Lineas[2]], [a.Lineas[0]], corrige: a.AutorizacionId);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.autorizacion.linea_con_trabajo"), (correccion.Estado, correccion.Codigo));

        // Cancelar mano de obra: con trabajo terminado, 422; con actividad abierta, 409; sin actividades, cancelada.
        Assert.Equal(HttpStatusCode.OK, (await AccionAsync(x, act, "terminar", new { lineaRealizada = false })).Estado);
        Task<RespuestaHttp> Cancelar(string linea, int version) =>
            e.ConClaveAsync(HttpMethod.Post, $"{Orden(x)}/lineas/{linea}/cancelar", x.Jefe, new { motivo = "El cliente lo hará después", version }, EscenarioTaller.NuevoId());
        Assert.Equal("tal.linea.con_trabajo_hecho", (await Cancelar(a.Lineas[0], await VersionAsync(x))).Codigo);
        Assert.Equal("tal.asignacion.actividad_abierta", (await Cancelar(a.Lineas[1], await VersionAsync(x))).Codigo);
        var cancelada = await Cancelar(a.Lineas[2], await VersionAsync(x));
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);
        Assert.Equal("cancelada", cancelada.Propiedad("estado"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_003_6_1_punto_7_iniciar_y_reasignar_a_la_vez_se_serializan_con_el_bloqueo_de_la_orden()
    {
        var falla = new FallaDeTaller();
        var x = await MarcoAsync(falla);
        using var e = x.E;
        var servicio = await e.ProductoAsync(x.T, "TAL-SER-MO", 1873.41m, tipo: "servicio");
        _ = await AutorizadaAsync(x, null, ("manoObra", servicio, 1m));
        var a1 = Id(await CrearActividadAsync(x, x.TecnicoId));
        e.Reloj.Ahora = Diez;

        // Cada petición espera en la barrera justo después de leer la orden (hasta 3 s). Con el FOR UPDATE de la orden la segunda no llega a leerla hasta que la primera
        // confirma: la barrera vence sola. Sin él, las dos llegan juntas y la prueba falla de forma limpia (no por cuelgue).
        var version = await VersionAsync(x); // antes de la barrera: toda lectura de la orden pasa por ella
        falla.BarreraDeAsignacion = new Barrier(2);
        var ambas = await Task.WhenAll(AccionAsync(x, a1, "iniciar", token: x.Jefe), AsignarAsync(x, null, x.OtroTecnicoId, motivo: "Cambio de turno", version: version));
        var (inicio, reasigna) = (ambas[0], ambas[1]);
        falla.BarreraDeAsignacion = null;
        Assert.False(falla.LlegaronJuntas, "Iniciar y reasignar leyeron la orden a la vez: falta el bloqueo de la orden.");
        Assert.NotEqual(HttpStatusCode.InternalServerError, inicio.Estado);
        Assert.NotEqual(HttpStatusCode.InternalServerError, reasigna.Estado);
        var tecnicoDeA1 = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(tecnico_id) FROM tal_actividad WHERE id = UUID_TO_BIN('{a1}')");
        if (reasigna.Estado == HttpStatusCode.Created)
        {
            // Ganó reasignar: la actividad pendiente pasó al nuevo técnico; el inicio, serializado detrás, responde lo que corresponda con ella ya movida.
            Assert.Equal(x.OtroTecnicoId, tecnicoDeA1);
            Assert.True(inicio.Estado is HttpStatusCode.OK or HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity, inicio.Texto);
        }
        else
        {
            // Ganó iniciar: la reasignación (con la versión anterior, o viendo la actividad corriendo) se rechaza y la actividad no se movió.
            Assert.True(inicio.Estado == HttpStatusCode.OK, inicio.Texto);
            Assert.Equal(HttpStatusCode.Conflict, reasigna.Estado);
            Assert.Contains(reasigna.Codigo, new[] { "tal.asignacion.actividad_abierta", "core.version_obsoleta" });
            Assert.Equal(x.TecnicoId, tecnicoDeA1);
            Assert.Equal(1, await e.ContarAsync("tal_asignacion", $"orden_id = UUID_TO_BIN('{x.Orden}') AND papel = 'responsable' AND hasta IS NULL AND tecnico_id = UUID_TO_BIN('{x.TecnicoId}')"));
        }

        Assert.Equal(inicio.Estado == HttpStatusCode.OK ? 1 : 0, await e.ContarAsync("tal_orden_evento", "accion = 'iniciar_trabajo' AND estado_nuevo = 'en_proceso'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task OC_16_filas_20_y_21_con_trabajo_iniciado_no_se_cancela_y_sin_iniciar_suelta_tecnico_bahia_y_actividades()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var cancela = await e.UsuarioConLimitesAsync("cancela", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.orden.cancelar"]);
        var servicio = await e.ProductoAsync(x.T, "TAL-CAN-MO", 1873.41m, tipo: "servicio");
        var a = await AutorizadaAsync(x, null, ("manoObra", servicio, 1m));
        var (_, unidad2) = await x.M.OtraUnidadAsync("ECO-2");
        var orden2 = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad2))).Propiedad("id")!;
        await AceptarAsync(x, orden2);
        _ = await AutorizadaAsync(x, orden2, ("manoObra", servicio, 1m));

        // Orden 1: el trabajo corrió y se pausó (en proceso): 409, aunque esté pausado (UC-TAL-12 EX1).
        var iniciada = Id(await CrearActividadAsync(x, x.TecnicoId, a.Lineas[0]));
        e.Reloj.Ahora = Diez;
        Assert.Equal(HttpStatusCode.OK, (await AccionAsync(x, iniciada, "iniciar")).Estado);
        e.Reloj.Ahora = Diez.AddMinutes(20);
        Assert.Equal(HttpStatusCode.OK, (await AccionAsync(x, iniciada, "pausar", new { motivo = "Comida" })).Estado);
        var negada = await e.ConClaveAsync(HttpMethod.Post, $"{Orden(x)}/cancelar", cancela, new { motivo = "El cliente desiste", version = await VersionAsync(x) }, EscenarioTaller.NuevoId());
        Assert.Equal((HttpStatusCode.Conflict, "tal.orden.transicion_invalida"), (negada.Estado, negada.Codigo));
        Assert.Equal("enProceso", await EstadoAsync(x));

        // Orden 2: un trabajo pendiente (nunca corrió) en autorizada: procede (fila 19); la actividad queda cancelada y se sueltan técnico y bahía.
        var pendiente = Id(await CrearActividadAsync(x, x.TecnicoId, orden: orden2));
        var cancelada = await e.ConClaveAsync(HttpMethod.Post, $"{Orden(x, orden2)}/cancelar", cancela, new { motivo = "El cliente desiste", version = await VersionAsync(x, orden2) }, EscenarioTaller.NuevoId());
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);
        Assert.Equal("cancelada", cancelada.Propiedad("estado"));
        Assert.Equal(1, await e.ContarAsync("tal_actividad", $"id = UUID_TO_BIN('{pendiente}') AND estado = 'cancelada' AND motivo_cancelacion = 'El cliente desiste'"));
        Assert.Equal(0, await e.ContarAsync("tal_asignacion", $"orden_id = UUID_TO_BIN('{orden2}') AND hasta IS NULL"));
        Assert.Equal(1, await e.ContarAsync("tal_asignacion", $"orden_id = UUID_TO_BIN('{x.Orden}') AND hasta IS NULL"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"orden_id = UUID_TO_BIN('{orden2}') AND estado = 'cancelada'"));
    }
}
