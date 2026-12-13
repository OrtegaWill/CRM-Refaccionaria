using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using Actividades = Plataforma.Pruebas.Integracion.Taller.ActividadesYTerminarTrabajoPruebas;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-536 (OC-17; SPEC-TAL-004 §6.1 punto 4; AC-TAL-18; BR-TAL-018 y BR-TAL-020): control de calidad y regreso a trabajo, por HTTP, con literales del contrato escritos aquí (L4) y datos
/// ficticios. El mecánico que trabajó también tiene el permiso de calidad: así la revisión independiente se prueba sin que la tape un 403.
/// </summary>
public sealed class CalidadPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Calidad(Actividades.Marco X, string Revisor);

    /// <summary>Orden con una línea de mano de obra autorizada, trabajada por «mecanico» y con el trabajo terminado: en control de calidad.</summary>
    private async Task<(Calidad C, string ManoObra)> EnCalidadAsync(Func<Actividades.Marco, Task>? antes = null, bool mecanicosRevisan = false)
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto, new FallaDeTaller());
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", Actividades.PermisosDelJefe);
        var revisor = await e.UsuarioConLimitesAsync("revisor", [.. Actividades.PermisosDelJefe, "tal.calidad.liberar"]);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync(
            "mecanico", [.. Actividades.PermisosDelMecanico, "tal.calidad.liberar", .. mecanicosRevisan ? ["tal.orden.consultar_todas"] : Array.Empty<string>()]);
        var (otro, _) = await e.CrearUsuarioConRolAsync(
            "mecanico2", [.. Actividades.PermisosDelMecanico, .. mecanicosRevisan ? ["tal.calidad.liberar"] : Array.Empty<string>()]);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Motor" });
        var tecnico2 = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = otro.Id, especialidades = "Frenos" });
        var bahia = await e.PublicarAsync("/api/v1/tal/bahias", m.Asesor, new { codigo = "B7", nombre = "Bahía B7" });
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Actividades.Marco(e, t, m, jefe, orden, tecnico.Propiedad("id")!, await e.TokenDeAsync("mecanico"), tecnico2.Propiedad("id")!, await e.TokenDeAsync("mecanico2"), bahia.Propiedad("id")!);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        await Actividades.AceptarAsync(x, orden);
        if (antes is not null)
        {
            await antes(x);
        }

        var servicio = await e.ProductoAsync(t, "TAL-CAL-MO", 1873.41m, tipo: "servicio");
        var a = await Actividades.AutorizadaAsync(x, null, ("manoObra", servicio, 1m));
        var actividad = Actividades.Id(await Actividades.CrearActividadAsync(x, x.TecnicoId, a.Lineas[0]));
        Assert.True((await Actividades.AccionAsync(x, actividad, "iniciar")).Estado == HttpStatusCode.OK);
        var terminada = await Actividades.AccionAsync(x, actividad, "terminar", new { lineaRealizada = true });
        Assert.True(terminada.Estado == HttpStatusCode.OK, terminada.Texto);
        var listo = await TerminarTrabajoAsync(x);
        Assert.True(listo.Estado == HttpStatusCode.OK, listo.Texto);
        return (new Calidad(x, revisor), a.Lineas[0]);
    }

    private static async Task<RespuestaHttp> TerminarTrabajoAsync(Actividades.Marco x) =>
        await x.E.ConClaveAsync(HttpMethod.Post, $"{Actividades.Orden(x)}/terminar-trabajo", x.Jefe, new { version = await Actividades.VersionAsync(x) }, EscenarioTaller.NuevoId());

    private static string Ruta(Calidad c) => $"{Actividades.Orden(c.X)}/calidad";

    private static async Task<RespuestaHttp> RevisarAsync(
        Calidad c, string resultado, object[]? pruebas = null, string? observaciones = "Se probó en el patio", string? motivo = null, object[]? retrabajos = null, string? listaId = null,
        object[]? respuestas = null, string? token = null, string? control = null, int? version = null, string? clave = null) =>
        await c.X.E.ConClaveAsync(
            HttpMethod.Post, Ruta(c), token ?? c.Revisor,
            new
            {
                controlId = control ?? EscenarioTaller.NuevoId(),
                resultado,
                listaId,
                respuestas,
                pruebas,
                motivo,
                observaciones,
                retrabajos,
                version = version ?? await Actividades.VersionAsync(c.X),
            }, clave ?? EscenarioTaller.NuevoId());

    private static object Prueba(string resultado) => new { descripcion = "Frenado en rampa", resultado, medicion = "12 m", nota = "Sin jaloneo" };

    private static object Retrabajo(Calidad c, string? linea, string? id = null) =>
        new { actividadId = id ?? EscenarioTaller.NuevoId(), lineaId = linea, descripcion = "Reapretar mordaza", tecnicoId = c.X.TecnicoId };

    [Fact(Timeout = 300_000)]
    public async Task AC_TAL_18_revision_independiente_regreso_a_trabajo_y_segunda_ronda()
    {
        var (c, manoObra) = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        var detalle = await e.ObtenerAsync(Actividades.Orden(x), c.Revisor);
        Assert.Contains("registrarCalidad", detalle.Cuerpo.GetProperty("acciones").EnumerateArray().Select(a => a.GetString()));

        // Sin permiso, 403; quien ejecutó, 422 BR-TAL-018 (AC-TAL-18); otro mecánico sin asignación no ve la orden.
        Assert.Equal(HttpStatusCode.Forbidden, (await RevisarAsync(c, "pasa", token: x.Jefe)).Estado);
        var propia = await RevisarAsync(c, "pasa", token: x.Mecanico);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-018"), (propia.Estado, propia.Codigo));
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync(Ruta(c), x.OtroMecanico)).Estado);

        Assert.Equal("tal.calidad.sin_contenido", (await RevisarAsync(c, "pasa", observaciones: " ")).Codigo);
        Assert.Equal("tal.calidad.prueba_incorrecta", (await RevisarAsync(c, "pasa", [Prueba("incorrecta")])).Codigo);
        Assert.Equal("tal.calidad.retrabajo_requerido", (await RevisarAsync(c, "noPasa")).Codigo);
        Assert.Equal("tal.calidad.retrabajo_requerido", (await RevisarAsync(c, "noPasa", motivo: "Rechina")).Codigo);
        Assert.Equal("core.datos_invalidos", (await RevisarAsync(c, "pasa", retrabajos: [Retrabajo(c, manoObra)])).Codigo);
        Assert.Equal("BR-TAL-003", (await RevisarAsync(c, "noPasa", motivo: "Rechina", retrabajos: [Retrabajo(c, Guid.CreateVersion7().ToString())])).Codigo);
        Assert.Equal(0, await e.ContarAsync("tal_control_calidad"));

        // «No pasa»: fila 13, con su retrabajo pendiente ligado al control; la mano de obra sigue realizada.
        var control = EscenarioTaller.NuevoId();
        var actividad = EscenarioTaller.NuevoId();
        var clave = EscenarioTaller.NuevoId();
        var version = await Actividades.VersionAsync(x);
        var regresa = await RevisarAsync(c, "noPasa", [Prueba("incorrecta")], motivo: "Rechina al frenar", retrabajos: [Retrabajo(c, manoObra, actividad)], control: control, version: version, clave: clave);
        Assert.True(regresa.Estado == HttpStatusCode.Created, regresa.Texto);
        Assert.Equal((1, "noPasa", "enProceso", control), (regresa.Cuerpo.GetProperty("ronda").GetInt32(), regresa.Propiedad("resultado"), regresa.Propiedad("estadoOrden"), regresa.Propiedad("controlId")));
        var repetida = await RevisarAsync(c, "noPasa", [Prueba("incorrecta")], motivo: "Rechina al frenar", retrabajos: [Retrabajo(c, manoObra, actividad)], control: control, version: version, clave: clave);
        Assert.Equal(HttpStatusCode.Created, repetida.Estado);
        var otraClave = await RevisarAsync(c, "noPasa", motivo: "Rechina", retrabajos: [Retrabajo(c, manoObra)], control: control);
        Assert.Equal((HttpStatusCode.Conflict, "tal.calidad.ya_registrada"), (otraClave.Estado, otraClave.Codigo));
        Assert.Equal(1, await e.ContarAsync("tal_actividad", $"id = UUID_TO_BIN('{actividad}') AND clase = 'retrabajo' AND estado = 'pendiente' AND control_calidad_id = UUID_TO_BIN('{control}')"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", $"id = UUID_TO_BIN('{manoObra}') AND estado = 'realizada'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_evento", "accion = 'calidad_no_pasa' AND estado_anterior = 'en_control_calidad' AND estado_nuevo = 'en_proceso'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'tal_control_calidad'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.calidad.registrada'"));
        var enProceso = await RevisarAsync(c, "pasa");
        Assert.Equal((HttpStatusCode.Conflict, "tal.orden.estado_no_admitido"), (enProceso.Estado, enProceso.Codigo));

        // El retrabajo se trabaja sin volver a marcar la línea, y «terminar el trabajo» abre la ronda siguiente.
        Assert.Equal("tal.orden.trabajo_incompleto", (await TerminarTrabajoAsync(x)).Codigo);
        Assert.True((await Actividades.AccionAsync(x, actividad, "iniciar")).Estado == HttpStatusCode.OK);
        var hecho = await Actividades.AccionAsync(x, actividad, "terminar", new { observaciones = "Reapretada" });
        Assert.True(hecho.Estado == HttpStatusCode.OK, hecho.Texto);
        Assert.True((await TerminarTrabajoAsync(x)).Estado == HttpStatusCode.OK);

        var vieja = await RevisarAsync(c, "pasa", version: version);
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (vieja.Estado, vieja.Codigo));
        var pasa = await RevisarAsync(c, "pasa", [Prueba("correcta"), Prueba("noAplica")]);
        Assert.True(pasa.Estado == HttpStatusCode.Created, pasa.Texto);
        Assert.Equal((2, "pasa", "enControlCalidad"), (pasa.Cuerpo.GetProperty("ronda").GetInt32(), pasa.Propiedad("resultado"), pasa.Propiedad("estadoOrden")));
        var otraVez = await RevisarAsync(c, "pasa");
        Assert.Equal((HttpStatusCode.Conflict, "tal.calidad.ya_aprobada"), (otraVez.Estado, otraVez.Codigo));

        var rondas = (await e.ObtenerAsync(Ruta(c), c.Revisor)).Cuerpo.GetProperty("elementos");
        Assert.Equal(["noPasa", "pasa"], rondas.EnumerateArray().Select(r => r.GetProperty("resultado").GetString()));
        Assert.Equal(("Rechina al frenar", actividad, "terminada", true),
            (rondas[0].GetProperty("motivo").GetString(), rondas[0].GetProperty("retrabajos")[0].GetProperty("actividadId").GetString(), rondas[0].GetProperty("retrabajos")[0].GetProperty("estado").GetString(),
                rondas[0].GetProperty("revisionIndependiente").GetBoolean()));
        Assert.Equal(["correcta", "noAplica"], rondas[1].GetProperty("pruebas").EnumerateArray().Select(p => p.GetProperty("resultado").GetString()));

        // Con el parámetro apagado, quien ejecutó sí revisa (solo «noPasa» tras un «pasa») y la ronda guarda cómo estaba.
        await e.ParametroAsync(x.T.Admin, "tal.calidad_revision_independiente", "sucursal", false);
        var apagada = await RevisarAsync(c, "noPasa", motivo: "Se oyó otra vez", retrabajos: [Retrabajo(c, manoObra)], token: x.Mecanico);
        Assert.True(apagada.Estado == HttpStatusCode.Created, apagada.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_control_calidad", "ronda = 3 AND revision_independiente = 0"));

        // Una orden de otra sucursal no existe para la sesión.
        await e.EjecutarAsync($"UPDATE tal_orden SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{x.Orden}')");
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync(Ruta(c), c.Revisor)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await RevisarAsync(c, "pasa", version: 1)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_TAL_018_cuenta_los_tramos_de_retrabajo_y_los_de_quien_ya_no_esta_asignado()
    {
        var (c, manoObra) = await EnCalidadAsync(mecanicosRevisan: true);
        using var e = c.X.E;
        var x = c.X;
        Assert.Equal(HttpStatusCode.Created, (await Actividades.AsignarAsync(x, null, x.OtroTecnicoId, papel: "apoyo")).Estado);

        // El retrabajo lo hace quien nunca hizo un trabajo en la orden: sus tramos son solo de retrabajo y aun así no puede revisar.
        var actividad = EscenarioTaller.NuevoId();
        var regresa = await RevisarAsync(c, "noPasa", motivo: "Rechina al frenar", retrabajos: [new { actividadId = actividad, lineaId = manoObra, descripcion = "Reapretar mordaza", tecnicoId = x.OtroTecnicoId }]);
        Assert.True(regresa.Estado == HttpStatusCode.Created, regresa.Texto);
        Assert.True((await Actividades.AccionAsync(x, actividad, "iniciar", token: x.OtroMecanico)).Estado == HttpStatusCode.OK);
        Assert.True((await Actividades.AccionAsync(x, actividad, "terminar", new { observaciones = "Reapretada" }, token: x.OtroMecanico)).Estado == HttpStatusCode.OK);
        Assert.True((await TerminarTrabajoAsync(x)).Estado == HttpStatusCode.OK);
        var porRetrabajo = await RevisarAsync(c, "pasa", token: x.OtroMecanico);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-018"), (porRetrabajo.Estado, porRetrabajo.Codigo));

        // Quien hizo el trabajo deja de ser responsable (sigue viendo la orden por su permiso): sus tramos siguen contando.
        var relevo = await Actividades.AsignarAsync(x, null, x.OtroTecnicoId, motivo: "Cambio de turno");
        Assert.True(relevo.Estado == HttpStatusCode.Created, relevo.Texto);
        Assert.Equal(0, await e.ContarAsync("tal_asignacion", $"tecnico_id = UUID_TO_BIN('{x.TecnicoId}') AND hasta IS NULL"));
        var relevado = await RevisarAsync(c, "pasa", token: x.Mecanico);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-018"), (relevado.Estado, relevado.Codigo));
        Assert.Equal(1, await e.ContarAsync("tal_control_calidad"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_004_6_1_punto_4_retrabajo_no_admite_tecnico_sin_asignar_o_inactivo_ni_linea_cancelada()
    {
        var (c, manoObra) = await EnCalidadAsync();
        using var e = c.X.E;
        var x = c.X;
        object Para(string tecnico) => new { actividadId = EscenarioTaller.NuevoId(), lineaId = manoObra, descripcion = "Reapretar mordaza", tecnicoId = tecnico };

        var sinAsignar = await RevisarAsync(c, "noPasa", motivo: "Rechina", retrabajos: [Para(x.OtroTecnicoId)]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.tecnico.no_asignado"), (sinAsignar.Estado, sinAsignar.Codigo));
        var apagado = await e.ReemplazarAsync($"/api/v1/tal/tecnicos/{x.OtroTecnicoId}", x.M.Asesor, new { activo = false, version = 1 });
        Assert.True(apagado.Estado == HttpStatusCode.OK, apagado.Texto);
        var inactivo = await RevisarAsync(c, "noPasa", motivo: "Rechina", retrabajos: [Para(x.OtroTecnicoId)]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "tal.tecnico.inactivo"), (inactivo.Estado, inactivo.Codigo));
        Assert.Equal(0, await e.ContarAsync("tal_control_calidad"));

        // Una línea cancelada no admite actividades: ni el retrabajo ni una nueva al regresar la orden a trabajo (BR-TAL-003).
        await e.EjecutarAsync($"UPDATE tal_orden_linea SET estado = 'cancelada', motivo_cancelacion = 'Prueba' WHERE id = UUID_TO_BIN('{manoObra}')");
        var cancelada = await RevisarAsync(c, "noPasa", motivo: "Rechina", retrabajos: [Retrabajo(c, manoObra)]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-003"), (cancelada.Estado, cancelada.Codigo));
        var regresa = await RevisarAsync(c, "noPasa", motivo: "Rechina", retrabajos: [Retrabajo(c, null)]);
        Assert.True(regresa.Estado == HttpStatusCode.Created, regresa.Texto);
        var actividad = await Actividades.CrearActividadAsync(x, x.TecnicoId, manoObra);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-003"), (actividad.Estado, actividad.Codigo));
        Assert.Equal(1, await e.ContarAsync("tal_actividad", $"orden_linea_id = UUID_TO_BIN('{manoObra}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_TAL_020_con_lista_de_calidad_vigente_se_exigen_sus_puntos_obligatorios_y_la_nota()
    {
        RespuestaHttp? lista = null;
        var (c, _) = await EnCalidadAsync(async x =>
        {
            lista = await x.E.PublicarAsync("/api/v1/tal/listas-verificacion", x.M.Asesor, new
            {
                nombre = "Salida ficticia",
                momento = "calidad",
                tipoUnidadId = x.M.Tipo,
                activa = true,
                puntos = new object[] { new { texto = "Luces encienden", tipoRespuesta = "si_no", obligatorio = true }, new { texto = "Limpieza", tipoRespuesta = "bien_regular_mal", obligatorio = false } },
            });
            Assert.True(lista.Estado == HttpStatusCode.Created, lista.Texto);
        });
        using var e = c.X.E;
        var listaId = lista!.Propiedad("id")!;
        var (luces, limpieza) = (EscenarioTaller.PuntoId(lista, 0), EscenarioTaller.PuntoId(lista, 1));

        var sinLista = await RevisarAsync(c, "pasa");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-020"), (sinLista.Estado, sinLista.Codigo));
        var sinPunto = await RevisarAsync(c, "pasa", listaId: listaId, respuestas: [new { puntoId = limpieza, respuesta = "bien" }]);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-020"), (sinPunto.Estado, sinPunto.Codigo));
        Assert.Equal("tal.lista.no_vigente", (await RevisarAsync(c, "pasa", listaId: Guid.CreateVersion7().ToString())).Codigo);
        Assert.Equal("core.datos_invalidos", (await RevisarAsync(c, "pasa", listaId: listaId, respuestas: [new { puntoId = luces, respuesta = "no" }])).Codigo);
        Assert.Equal("core.datos_invalidos", (await RevisarAsync(c, "pasa", listaId: listaId, respuestas: [new { puntoId = luces, respuesta = "quizá" }])).Codigo);
        Assert.Equal(0, await e.ContarAsync("tal_control_calidad"));

        // Con la nota, un «no» no impide pasar; sin observaciones ni pruebas basta la lista.
        var pasa = await RevisarAsync(
            c, "pasa", observaciones: null, listaId: listaId,
            respuestas: [new { puntoId = luces, respuesta = "no", nota = "Fusible repuesto" }, new { puntoId = limpieza, respuesta = "regular" }]);
        Assert.True(pasa.Estado == HttpStatusCode.Created, pasa.Texto);
        Assert.Equal(2, await e.ContarAsync("tal_verificacion_respuesta", "momento = 'calidad' AND ronda = 1"));
        var ronda = (await e.ObtenerAsync(Ruta(c), c.Revisor)).Cuerpo.GetProperty("elementos")[0];
        Assert.Equal(listaId, ronda.GetProperty("listaId").GetString());
        Assert.Equal(["Fusible repuesto", null], ronda.GetProperty("respuestas").EnumerateArray().Select(r => r.GetProperty("nota").GetString()));
    }

    [Fact(Timeout = 300_000)]
    public async Task SPEC_TAL_004_6_1_punto_4_dos_controles_a_la_vez_con_la_misma_version_uno_gana_y_el_otro_409()
    {
        var (c, _) = await EnCalidadAsync();
        using var e = c.X.E;
        var version = await Actividades.VersionAsync(c.X);
        var dos = await Task.WhenAll(RevisarAsync(c, "pasa", version: version), RevisarAsync(c, "pasa", version: version));
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], dos.Select(r => r.Estado).Order());
        Assert.Equal(1, await e.ContarAsync("tal_control_calidad"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'tal.calidad.registrada'"));
    }
}
