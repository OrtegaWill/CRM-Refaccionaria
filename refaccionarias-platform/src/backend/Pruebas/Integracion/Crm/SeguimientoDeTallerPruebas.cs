using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Crm.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>
/// IT-580 (CRM OC-31; SPEC-TAL-005 §5.1, PA-1 a PA-3 y P3; US-CRM-004, CP-CRM-51, BR-CRM-004): Seguimiento con las fuentes reales de taller. La orden, la versión y el hallazgo se siembran por SQL; lo demás va por la API.
/// </summary>
public sealed class SeguimientoDeTallerPruebas(MySqlDesechable mysql) : PruebaDeCrm(mysql)
{
    private const string Seguimiento = "/api/v1/crm/seguimiento";
    private const string Elaborar = "tal.presupuesto.elaborar";
    private const string OrdenesTodas = "tal.orden.consultar_todas";

    private static Task<UsuarioCrm> AsesorAsync(EscenarioDeSesion e, string nombre, params string[] mas) => e.UsuarioAsync(nombre, [EscenarioCrm.Registrar, Elaborar, .. mas]);

    private static Task CorrerAsync(EscenarioDeSesion e) => e.EnOperacionAsync(s => s.GetRequiredService<RevisarTareasDeCrm>().EjecutarAsync(CancellationToken.None));

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private static int _folio;

    private static async Task<Guid> OrdenAsync(EscenarioDeSesion e, string estado, string cliente, Guid asesor, Guid? sucursal = null)
    {
        var id = Guid.NewGuid();
        var folio = Interlocked.Increment(ref _folio);
        await e.EjecutarAsync(
            "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, "
            + $"unidad_descripcion, motivo_ingreso, asesor_id, entregada_en, creado_en) VALUES ({B(id)}, {B(EscenarioDeSesion.EmpresaId)}, {B(sucursal ?? EscenarioDeSesion.SucursalId)}, 'T', {folio}, 'T{folio}', '{estado}', "
            + $"UTC_TIMESTAMP(3), {B(Guid.Parse(cliente))}, 'Cliente Ficticio Taller', {B(Guid.NewGuid())}, {B(Guid.NewGuid())}, 'U-{folio}', 'Unidad ficticia', 'Motivo ficticio', {B(asesor)}, {(estado == "entregada" ? "UTC_TIMESTAMP(3)" : "NULL")}, UTC_TIMESTAMP(3))");
        return id;
    }

    /// <summary>Una versión enviada por <paramref name="quien"/> en el estado dado; devuelve su identificador y el de su orden.</summary>
    private static async Task<string> PresupuestoAsync(EscenarioDeSesion e, string cliente, Guid quien, string estadoOrden, string estado, int vigenciaEnDias, Guid? sucursal = null)
    {
        var orden = await OrdenAsync(e, estadoOrden, cliente, quien, sucursal);
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_presupuesto (id, empresa_id, sucursal_id, orden_id, version_numero, es_complementario, estado, vigente_hasta, moneda, precios_con_impuesto, total, huella, enviado_en, enviado_por, creado_en) VALUES ("
            + $"{B(id)}, {B(EscenarioDeSesion.EmpresaId)}, {B(sucursal ?? EscenarioDeSesion.SucursalId)}, {B(orden)}, 1, 0, '{estado}', '{e.Dia(vigenciaEnDias)}', 'MXN', 1, 550, REPEAT('a', 64), UTC_TIMESTAMP(3), {B(quien)}, UTC_TIMESTAMP(3))");
        return id.ToString();
    }

    private static async Task<string> RecomendacionAsync(EscenarioDeSesion e, string cliente, Guid asesor)
    {
        var orden = await OrdenAsync(e, "entregada", cliente, asesor);
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_hallazgo (id, empresa_id, sucursal_id, orden_id, numero, descripcion, gravedad, clase, origen, estado, registro_id, creado_en) VALUES ("
            + $"{B(id)}, {B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}, {B(orden)}, 1, 'Trabajo ficticio', 'baja', 'recomendacion', 'diagnostico', 'abierto', {B(asesor)}, UTC_TIMESTAMP(3))");
        return id.ToString();
    }

    private static string[] Ids(RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.OK, r.Estado + " " + r.Texto);
        return [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(f => f.GetProperty("id").GetString()!)];
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_CRM_51_US_CRM_004_un_presupuesto_rechazado_y_una_recomendacion_salen_en_mi_lista_y_admiten_tarea_e_interaccion()
    {
        using var e = await EscenarioAsync();
        var ana = await AsesorAsync(e, "ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Ficticio Taller");
        var rechazado = await PresupuestoAsync(e, cliente, ana.Id, "rechazada", "rechazado", 1);
        var recomendacion = await RecomendacionAsync(e, cliente, ana.Id);

        var lista = await e.ObtenerAsync($"{Seguimiento}?tipo=tal.presupuesto", ana.Token);
        var recomendados = await e.ObtenerAsync($"{Seguimiento}?tipo=tal.recomendacion", ana.Token);

        Assert.Equal([rechazado], Ids(lista));
        var fila = lista.Cuerpo.GetProperty("datos")[0];
        Assert.Equal("rechazada", fila.GetProperty("estado").GetString());
        Assert.False(fila.GetProperty("porVencer").GetBoolean());
        Assert.Equal([recomendacion], Ids(recomendados));

        foreach (var (tipo, id) in new[] { ("tal.presupuesto", rechazado), ("tal.recomendacion", recomendacion) })
        {
            var tarea = await e.PublicarAsync("/api/v1/crm/tareas", ana.Token, new { terceroId = cliente, asunto = "Recuperar la venta", fechaCompromiso = e.Dia(2), relacionado = new { tipo, id } });
            Assert.True(tarea.Estado == HttpStatusCode.Created, tarea.Texto);
            var interaccion = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "llamada", resumen = "Se le llamó", relacionado = new { tipo, id } });
            Assert.True(interaccion.Estado == HttpStatusCode.Created, interaccion.Texto);
            var conSeguimiento = (await e.ObtenerAsync($"{Seguimiento}?tipo={tipo}", ana.Token)).Cuerpo.GetProperty("datos")[0];
            Assert.Equal("Recuperar la venta", conSeguimiento.GetProperty("tareaAbierta").GetProperty("asunto").GetString());
            Assert.Equal("llamada", conSeguimiento.GetProperty("ultimaInteraccion").GetProperty("tipo").GetString());
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task PA_1_P3_el_presupuesto_presupuestado_que_vence_manana_sale_por_vencer_y_la_tarea_diaria_no_crea_tareas_de_taller()
    {
        using var e = await EscenarioAsync();
        var m = await e.ConVentasAsync(vigenciaDias: 1);
        var ana = await AsesorAsync(e, "ana", EscenarioCrm.CotizacionCrear);
        var presupuesto = await PresupuestoAsync(e, m.Cliente, ana.Id, "presupuestada", "enviado", 1);
        _ = await RecomendacionAsync(e, m.Cliente, ana.Id);
        var (cotizacion, _) = await e.CotizarAsync(m, ana.Token);

        var porVencer = await e.ObtenerAsync($"{Seguimiento}?tipo=tal.presupuesto&vista=porVencer", ana.Token);
        Assert.Equal([presupuesto], Ids(porVencer));
        var fila = porVencer.Cuerpo.GetProperty("datos")[0];
        Assert.Equal("presupuestada", fila.GetProperty("estado").GetString());
        Assert.True(fila.GetProperty("porVencer").GetBoolean());

        await e.InterruptorAsync(m.T.Admin, true);
        await CorrerAsync(e);

        // La cotización sí genera la suya (la tarea corrió); ni el presupuesto ni la recomendación.
        Assert.Equal(1, await e.ContarAsync("crm_tarea", $"origen = 'automatica' AND relacionado_id = {B(Guid.Parse(cotizacion))}"));
        Assert.Equal(1, await e.ContarAsync("crm_tarea", "origen = 'automatica'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CRM_004_la_automatica_de_un_presupuesto_autorizado_o_rechazado_se_cierra_y_la_de_uno_sin_respuesta_no()
    {
        using var e = await EscenarioAsync();
        var ana = await AsesorAsync(e, "ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Ficticio Taller");
        var casos = new[]
        {
            (Id: await PresupuestoAsync(e, cliente, ana.Id, "autorizada", "autorizado", 5), Resultado: (string?)"autorizada"),
            (Id: await PresupuestoAsync(e, cliente, ana.Id, "rechazada", "rechazado", 5), Resultado: "rechazada"),
            (Id: await PresupuestoAsync(e, cliente, ana.Id, "presupuestada", "enviado", 5), Resultado: null),
        };
        foreach (var (id, _) in casos)
        {
            // Una automática de taller solo existe si se creó antes de esta regla: se siembra a mano.
            await e.EjecutarAsync(
                "INSERT INTO crm_tarea (id, empresa_id, sucursal_id, tercero_id, asunto, responsable_id, fecha_compromiso, estado, origen, origen_clave, relacionado_tipo, relacionado_id, relacionado_folio, creado_en, version) VALUES ("
                + $"UUID_TO_BIN(UUID()), {B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}, {B(Guid.Parse(cliente))}, 'Dar seguimiento', {B(ana.Id)}, '{e.Dia(5)}', 'abierta', 'automatica', 'x:{id}', "
                + $"'tal.presupuesto', {B(Guid.Parse(id))}, 'T v1', UTC_TIMESTAMP(3), 1)");
        }

        await CorrerAsync(e);

        foreach (var (id, resultado) in casos)
        {
            var donde = $"relacionado_id = {B(Guid.Parse(id))}";
            Assert.Equal(resultado is null ? "abierta" : "cerrada", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM crm_tarea WHERE {donde}"));
            if (resultado is not null)
            {
                Assert.EndsWith($" v1 quedó {resultado}.", await e.ConsultarEscalarAsync<string>($"SELECT resultado FROM crm_tarea WHERE {donde}"), StringComparison.Ordinal);
            }
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task PA_3_BR_CRM_004_sin_permiso_no_hay_fuente_y_sin_ver_todos_no_se_ve_ni_se_enlaza_lo_de_otro_asesor_ni_de_otra_sucursal()
    {
        using var e = await EscenarioAsync();
        var ana = await AsesorAsync(e, "ana");
        var soloCrm = await AsesorAsync(e, "solocrm", EscenarioCrm.TodasLasTareas);
        var supervisor = await AsesorAsync(e, "supervisor", EscenarioCrm.TodasLasTareas, OrdenesTodas);
        var sinElaborar = await e.UsuarioAsync("sinelaborar", EscenarioCrm.Registrar, OrdenesTodas);
        var beto = await AsesorAsync(e, "beto");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Ficticio Taller");
        var deAna = await PresupuestoAsync(e, cliente, ana.Id, "presupuestada", "enviado", 1);
        var deBeto = await PresupuestoAsync(e, cliente, beto.Id, "presupuestada", "enviado", 2);
        var deOtraSucursal = await PresupuestoAsync(e, cliente, ana.Id, "presupuestada", "enviado", 3, EscenarioDeSesion.OtraSucursalId);
        const string Lista = Seguimiento + "?tipo=tal.presupuesto";

        Assert.Equal([deAna], Ids(await e.ObtenerAsync(Lista, ana.Token)));
        Assert.Equal(0, (await e.ObtenerAsync(Lista, soloCrm.Token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal([deAna, deBeto], Ids(await e.ObtenerAsync(Lista, supervisor.Token)));
        Assert.DoesNotContain("tal.", (await e.ObtenerAsync(Seguimiento, sinElaborar.Token)).Cuerpo.GetProperty("fuentes").GetRawText(), StringComparison.Ordinal);
        Assert.Equal("core.datos_invalidos", (await e.ObtenerAsync(Lista, sinElaborar.Token)).Codigo);

        foreach (var (quien, documento) in new[] { (ana, deBeto), (ana, deOtraSucursal), (supervisor, deOtraSucursal), (sinElaborar, deAna) })
        {
            var r = await e.PublicarAsync("/api/v1/crm/tareas", quien.Token, new { terceroId = cliente, asunto = "Ajeno", fechaCompromiso = e.Dia(2), relacionado = new { tipo = "tal.presupuesto", id = documento } });
            Assert.Equal("crm.relacionado.no_valido", r.Codigo);
        }

        Assert.Equal(0, await e.ContarAsync("crm_tarea"));
    }
}
