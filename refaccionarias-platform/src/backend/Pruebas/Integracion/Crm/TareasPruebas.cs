using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Dominio;
using Plataforma.Crm.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>SPEC-CRM-001 §6.1 puntos 3, 5, 6 y 12 (IT-060 parte 1): tareas, aislamiento, transiciones, responsables, hoy local y datos personales.</summary>
public sealed class TareasPruebas(MySqlDesechable mysql) : PruebaDeCrm(mysql)
{
    [Fact(Timeout = 120_000)]
    public async Task P1_AC_CRM_01_sin_fecha_o_sin_asunto_422_sin_fila_bitacora_ni_evento_y_sin_responsable_queda_quien_la_crea()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Uno Ficticio");

        var sinFecha = await e.PublicarAsync("/api/v1/crm/tareas", ana.Token, new { terceroId = cliente, asunto = "Llamar" });
        var sinAsunto = await e.PublicarAsync("/api/v1/crm/tareas", ana.Token, new { terceroId = cliente, fechaCompromiso = e.Dia(1) });
        var sinResponsable = await e.TareaAsync(ana, cliente, "Llamar por el pedido", 1);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinFecha.Estado);
        Assert.Equal("core.datos_invalidos", sinFecha.Codigo);
        Assert.Contains(sinFecha.Cuerpo.GetProperty("detalle").EnumerateArray(), d => d.GetProperty("campo").GetString() == "fechaCompromiso");
        Assert.Equal("core.datos_invalidos", sinAsunto.Codigo);
        Assert.Equal(HttpStatusCode.Created, sinResponsable.Estado);
        Assert.Equal(ana.Id.ToString(), sinResponsable.Cuerpo.GetProperty("responsable").GetProperty("id").GetString());
        Assert.Equal(1, await e.ContarAsync("crm_tarea"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'crm_tarea'"));
        Assert.Equal(1, await e.EventosAsync("crm.tarea.creada"));
        var pasada = await e.TareaAsync(ana, cliente, "Tarde", -1);
        Assert.Equal("crm.tarea.fecha_pasada", pasada.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task P3_AC_CRM_03_con_solo_ter_y_crm_habilitados_interaccion_y_tarea_se_guardan_y_se_consultan()
    {
        using var e = await EscenarioAsync();
        foreach (var modulo in new[] { "ven", "pos", "fin", "inv", "com", "rep", "aut", "fis", "tal" })
        {
            await e.EjecutarAsync($"INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en, version) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{modulo}', 0, UTC_TIMESTAMP(3), 1)");
        }

        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Solo Ter");

        var interaccion = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "llamada", resumen = "Pidió precio de balatas", tarea = new { asunto = "Enviar precio", fechaCompromiso = e.Dia(2) } });
        var lista = await e.ObtenerAsync($"/api/v1/crm/interacciones?terceroId={cliente}", ana.Token);
        var tareas = await e.ObtenerAsync("/api/v1/crm/tareas", ana.Token);

        Assert.Equal(HttpStatusCode.Created, interaccion.Estado);
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, tareas.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(cliente, tareas.Cuerpo.GetProperty("datos")[0].GetProperty("tercero").GetProperty("id").GetString());
    }

    [Fact(Timeout = 120_000)]
    public async Task P4_CP_CRM_50_una_tarea_de_hoy_sale_en_para_hoy_y_al_dia_siguiente_en_vencidas_y_en_el_equipo_del_gerente_sin_la_tarea_programada()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var gerente = await e.GerenteAsync("gerente");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Pendiente");
        _ = await e.TareaOkAsync(ana, cliente, "Entregar cotización", 0);

        var hoy = await e.ObtenerAsync("/api/v1/crm/pendientes", ana.Token);
        e.Reloj.Avanzar(TimeSpan.FromDays(1));
        var manana = await e.ObtenerAsync("/api/v1/crm/pendientes", ana.Token);
        var delGerente = await e.ObtenerAsync("/api/v1/crm/pendientes", gerente.Token);

        Assert.Equal(1, hoy.Cuerpo.GetProperty("paraHoy").GetInt32());
        Assert.Equal(0, hoy.Cuerpo.GetProperty("vencidas").GetInt32());
        Assert.False(hoy.Cuerpo.TryGetProperty("equipo", out _));
        Assert.Equal(1, manana.Cuerpo.GetProperty("vencidas").GetInt32());
        Assert.Equal(0, manana.Cuerpo.GetProperty("paraHoy").GetInt32());
        Assert.Equal(1, delGerente.Cuerpo.GetProperty("equipo").GetProperty("vencidas").GetInt32());
        Assert.Equal(0, delGerente.Cuerpo.GetProperty("vencidas").GetInt32());
        Assert.Equal(0, await e.EventosAsync("crm.tarea.vencida"));
    }

    [Fact(Timeout = 120_000)]
    public async Task P5_BR_CRM_002_interaccion_con_tarea_no_valida_no_guarda_ninguna_y_valida_publica_dos_eventos_en_orden_con_la_misma_operacion()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Doble");

        var mala = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "nota", resumen = "Texto uno", tarea = new { asunto = "Vieja", fechaCompromiso = e.Dia(-3) } });
        Assert.Equal("crm.tarea.fecha_pasada", mala.Codigo);
        Assert.Equal(0, await e.ContarAsync("crm_interaccion"));
        Assert.Equal(0, await e.ContarAsync("crm_tarea"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo LIKE 'crm.%'"));

        var buena = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "visita", resumen = "Texto dos", tarea = new { asunto = "Nueva", fechaCompromiso = e.Dia(1) } });

        Assert.Equal(HttpStatusCode.Created, buena.Estado);
        Assert.NotNull(buena.Cuerpo.GetProperty("tarea").GetProperty("id").GetString());
        Assert.Equal(
            1, await e.ConsultarEscalarAsync<long>(
                "SELECT COUNT(*) FROM syn_bandeja_salida a JOIN syn_bandeja_salida b ON a.operacion_id = b.operacion_id WHERE a.tipo = 'crm.interaccion.registrada' AND b.tipo = 'crm.tarea.creada' AND a.secuencia < b.secuencia"));
        var otraRelacionado = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "nota", resumen = "Con documento", relacionado = new { tipo = "ven.cotizacion", id = Guid.NewGuid() } });
        Assert.Equal("crm.relacionado.no_valido", otraRelacionado.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task P6_BR_CRM_aislamiento_un_vendedor_no_ve_la_tarea_de_otro_el_gerente_si_direccion_solo_lee_y_otra_sucursal_o_empresa_son_404()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var beto = await e.VendedorAsync("beto");
        var gerente = await e.GerenteAsync("gerente");
        var direccion = await e.UsuarioAsync("direccion", EscenarioCrm.TodasLasTareas);
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Aislado");
        var id = await e.TareaOkAsync(ana, cliente, "Tarea de Ana", 3);
        var ruta = $"/api/v1/crm/tareas/{id}";

        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync(ruta, beto.Token)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync(ruta, beto.Token, new { asunto = "Otro", version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync(ruta + "/reasignar", beto.Token, new { responsableId = beto.Id, version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync(ruta + "/cerrar", beto.Token, new { resultado = "x", version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/crm/tareas?alcance=equipo", beto.Token)).Estado);
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/crm/tareas", beto.Token)).Cuerpo.GetProperty("total").GetInt32());

        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(ruta, gerente.Token)).Estado);
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/crm/tareas?alcance=equipo", gerente.Token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync(ruta, direccion.Token)).Estado);
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/crm/tareas?alcance=equipo", direccion.Token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ReemplazarAsync(ruta, direccion.Token, new { asunto = "No", version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync("/api/v1/crm/tareas", direccion.Token, new { terceroId = cliente, asunto = "No", fechaCompromiso = e.Dia(1) })).Estado);

        // Otra sucursal y otra empresa: la fila existe pero no es de esta sucursal ni de esta empresa.
        var ajenaSucursal = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO crm_tarea (id, empresa_id, sucursal_id, tercero_id, asunto, responsable_id, fecha_compromiso, estado, origen, creado_en, creado_por, version) "
            + $"SELECT UUID_TO_BIN('{ajenaSucursal}'), empresa_id, UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), tercero_id, 'Otra sucursal', responsable_id, fecha_compromiso, 'abierta', 'manual', UTC_TIMESTAMP(3), creado_por, 1 FROM crm_tarea WHERE id = UUID_TO_BIN('{id}')");
        var otraEmpresaTercero = Guid.NewGuid();
        var ajenaEmpresa = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en, version) VALUES "
            + $"(UUID_TO_BIN('{otraEmpresaTercero}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'moral', 'Tercero de otra empresa', 'tercero de otra empresa', UTC_TIMESTAMP(3), 1)");
        await e.EjecutarAsync(
            "INSERT INTO crm_tarea (id, empresa_id, sucursal_id, tercero_id, asunto, responsable_id, fecha_compromiso, estado, origen, creado_en, creado_por, version) "
            + $"SELECT UUID_TO_BIN('{ajenaEmpresa}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}'), UUID_TO_BIN('{otraEmpresaTercero}'), 'Otra empresa', responsable_id, fecha_compromiso, 'abierta', 'manual', UTC_TIMESTAMP(3), creado_por, 1 FROM crm_tarea WHERE id = UUID_TO_BIN('{id}')");
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/crm/tareas/{ajenaSucursal}", gerente.Token)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync($"/api/v1/crm/tareas/{ajenaSucursal}/cerrar", gerente.Token, new { resultado = "x", version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/crm/tareas/{ajenaEmpresa}", gerente.Token)).Estado);
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/crm/tareas?alcance=equipo", gerente.Token)).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 120_000)]
    public async Task P7_cerrar_exige_resultado_dos_cierres_a_la_vez_dejan_un_ganador_y_una_cerrada_no_se_corrige_ni_se_reasigna()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var beto = await e.VendedorAsync("beto");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Cierre");
        var id = await e.TareaOkAsync(ana, cliente, "Cerrar pronto", 2);
        var ruta = $"/api/v1/crm/tareas/{id}";

        var sinResultado = await e.PublicarAsync(ruta + "/cerrar", ana.Token, new { resultado = "  ", version = 1 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinResultado.Estado);
        Assert.Equal("crm.tarea.resultado_requerido", sinResultado.Codigo);
        var versionVieja = await e.ReemplazarAsync(ruta, ana.Token, new { asunto = "Otro asunto", version = 7 });
        Assert.Equal("core.version_obsoleta", versionVieja.Codigo);

        var reasignada = await e.PublicarAsync(ruta + "/reasignar", ana.Token, new { responsableId = beto.Id, version = 1 });
        Assert.Equal(HttpStatusCode.OK, reasignada.Estado);
        Assert.Equal(2, reasignada.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync(ruta, ana.Token)).Estado);

        var carreras = await Task.WhenAll(Enumerable.Range(1, 6).Select(i => e.PublicarAsync(ruta + "/cerrar", beto.Token, new { resultado = "Resultado " + i, version = 2 })));

        Assert.Equal(1, carreras.Count(r => r.Estado == HttpStatusCode.OK));
        Assert.All(carreras.Where(r => r.Estado != HttpStatusCode.OK), r => Assert.Equal("crm.tarea.transicion_invalida", r.Codigo));
        Assert.Equal(1, await e.EventosAsync("crm.tarea.cerrada"));
        Assert.Equal("crm.tarea.transicion_invalida", (await e.ReemplazarAsync(ruta, beto.Token, new { asunto = "Tarde", version = 3 })).Codigo);
        Assert.Equal("crm.tarea.transicion_invalida", (await e.PublicarAsync(ruta + "/reasignar", beto.Token, new { responsableId = ana.Id, version = 3 })).Codigo);
        var cerradas = await e.ObtenerAsync("/api/v1/crm/tareas?estado=cerrada", beto.Token);
        Assert.Equal(1, cerradas.Cuerpo.GetProperty("total").GetInt32());
        // Diseño 2026-12: «todos» trae abiertas y cerradas juntas.
        var todas = await e.ObtenerAsync("/api/v1/crm/tareas?estado=todos", beto.Token);
        var abiertas = await e.ObtenerAsync("/api/v1/crm/tareas", beto.Token);
        Assert.Equal(abiertas.Cuerpo.GetProperty("total").GetInt32() + 1, todas.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(JsonValueKindNull, cerradas.Cuerpo.GetProperty("datos")[0].GetProperty("vencimiento").ValueKind);
    }

    private const System.Text.Json.JsonValueKind JsonValueKindNull = System.Text.Json.JsonValueKind.Null;

    [Fact(Timeout = 120_000)]
    public async Task P8_un_responsable_inactivo_o_sin_permiso_o_de_otra_sucursal_es_422_y_uno_dado_de_baja_deja_sus_tareas_sin_responsable_hasta_reasignarlas()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var gerente = await e.GerenteAsync("gerente");
        var inactivo = await e.VendedorAsync("inactivo");
        var soloConsulta = await e.UsuarioAsync("consulta", EscenarioCrm.TodasLasTareas);
        var (deOtraSucursal, _) = await e.CrearUsuarioConRolAsync("otrasucursal", [EscenarioCrm.Registrar], TipoDeAlcance.Sucursal, EscenarioDeSesion.OtraSucursalId);
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Responsable");

        var porBaja = await e.TareaOkAsync(gerente, cliente, "Será huérfana", 2, inactivo.Id);
        await e.EjecutarAsync($"UPDATE core_usuario SET estado = 'desactivado' WHERE id = UUID_TO_BIN('{inactivo.Id}')");

        Assert.Equal("crm.tarea.responsable_no_valido", (await e.TareaAsync(gerente, cliente, "A inactivo", 1, inactivo.Id)).Codigo);
        Assert.Equal("crm.tarea.responsable_no_valido", (await e.TareaAsync(gerente, cliente, "A consulta", 1, soloConsulta.Id)).Codigo);
        Assert.Equal("crm.tarea.responsable_no_valido", (await e.TareaAsync(gerente, cliente, "A otra sucursal", 1, deOtraSucursal.Id)).Codigo);
        var sin = await e.ObtenerAsync("/api/v1/crm/tareas?alcance=equipo&sinResponsable=true", gerente.Token);
        Assert.Equal(1, sin.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(porBaja, sin.Cuerpo.GetProperty("datos")[0].GetProperty("id").GetString());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/crm/pendientes", gerente.Token)).Cuerpo.GetProperty("equipo").GetProperty("sinResponsable").GetInt32());
        Assert.Equal("crm.tarea.responsable_no_valido", (await e.PublicarAsync($"/api/v1/crm/tareas/{porBaja}/reasignar", gerente.Token, new { responsableId = inactivo.Id, version = 1 })).Codigo);

        var reasignada = await e.PublicarAsync($"/api/v1/crm/tareas/{porBaja}/reasignar", gerente.Token, new { responsableId = ana.Id, version = 1 });

        Assert.Equal(HttpStatusCode.OK, reasignada.Estado);
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/crm/tareas?alcance=equipo&sinResponsable=true", gerente.Token)).Cuerpo.GetProperty("total").GetInt32());
        var responsables = await e.ObtenerAsync("/api/v1/crm/responsables", gerente.Token);
        Assert.DoesNotContain(responsables.Cuerpo.GetProperty("datos").EnumerateArray(), r => r.GetProperty("id").GetString() == inactivo.Id.ToString());
        Assert.Contains(responsables.Cuerpo.GetProperty("datos").EnumerateArray(), r => r.GetProperty("id").GetString() == ana.Id.ToString());
    }

    [Fact(Timeout = 120_000)]
    public async Task H7_SPEC_CRM_001_6_1_punto5_sin_responsable_solo_aplica_a_tareas_abiertas_cerrada_es_422()
    {
        using var e = await EscenarioAsync();
        var gerente = await e.GerenteAsync("gerente");

        var cerradas = await e.ObtenerAsync("/api/v1/crm/tareas?alcance=equipo&sinResponsable=true&estado=cerrada", gerente.Token);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, cerradas.Estado);
        Assert.Equal("core.datos_invalidos", cerradas.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task P10_FR_CRM_003_la_tarea_programada_avisa_una_vez_por_fecha_compromiso_no_repite_y_no_sube_la_version()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Aviso");
        var id = await e.TareaOkAsync(ana, cliente, "Se vencerá", 0);
        e.Reloj.Avanzar(TimeSpan.FromDays(1));

        var primera = await e.EnOperacionAsync(s => s.GetRequiredService<RevisarTareasDeCrm>().EjecutarAsync(CancellationToken.None));
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<RevisarTareasDeCrm>().EjecutarAsync(CancellationToken.None));

        Assert.Contains("1 tareas vencidas", primera, StringComparison.Ordinal);
        Assert.Equal(1, await e.EventosAsync("crm.tarea.vencida"));
        Assert.Equal(1, (await e.ObtenerAsync($"/api/v1/crm/tareas/{id}", ana.Token)).Cuerpo.GetProperty("version").GetInt32());

        var nueva = await e.ReemplazarAsync($"/api/v1/crm/tareas/{id}", ana.Token, new { fechaCompromiso = e.Dia(1), version = 1 });
        Assert.Equal(HttpStatusCode.OK, nueva.Estado);
        e.Reloj.Avanzar(TimeSpan.FromDays(2));
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<RevisarTareasDeCrm>().EjecutarAsync(CancellationToken.None));
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<RevisarTareasDeCrm>().EjecutarAsync(CancellationToken.None));

        Assert.Equal(2, await e.EventosAsync("crm.tarea.vencida"));
        Assert.Equal(2, (await e.ObtenerAsync($"/api/v1/crm/tareas/{id}", ana.Token)).Cuerpo.GetProperty("version").GetInt32());
    }

    [Fact(Timeout = 120_000)]
    public async Task P10_FR_CRM_003_las_ya_avisadas_no_ocupan_el_lote_y_la_nueva_vencida_se_avisa()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Lote");
        var id = await e.TareaOkAsync(ana, cliente, "Recién vencida", 0);
        // 201 tareas más antiguas, todas ya avisadas para su fecha: llenan el lote de 200 si la consulta no las excluye.
        await e.EjecutarAsync(
            "INSERT INTO crm_tarea (id, empresa_id, sucursal_id, tercero_id, asunto, responsable_id, fecha_compromiso, estado, origen, vencida_avisada_para, creado_en, version) "
            + "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 201) "
            + "SELECT UUID_TO_BIN(UUID()), t.empresa_id, t.sucursal_id, t.tercero_id, 'Ya avisada', t.responsable_id, DATE_SUB(t.fecha_compromiso, INTERVAL 10 DAY), 'abierta', 'manual', "
            + "DATE_SUB(t.fecha_compromiso, INTERVAL 10 DAY), t.creado_en, 1 FROM crm_tarea t CROSS JOIN n WHERE t.id = UUID_TO_BIN('" + id + "')");
        e.Reloj.Avanzar(TimeSpan.FromDays(1));

        var resumen = await e.EnOperacionAsync(s => s.GetRequiredService<RevisarTareasDeCrm>().EjecutarAsync(CancellationToken.None));

        Assert.Contains("1 tareas vencidas", resumen, StringComparison.Ordinal);
        Assert.Equal(1, await e.EventosAsync("crm.tarea.vencida"));
    }

    [Fact(Timeout = 120_000)]
    public async Task P13_el_hoy_y_lo_vencido_son_los_de_la_zona_de_la_sucursal_y_no_los_universales()
    {
        using var e = await EscenarioAsync();
        await e.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = 'America/Mexico_City' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente de Zona");
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 0, 30, 0, TimeSpan.Zero); // 18:30 del 30 de noviembre en la sucursal
        var id = (await e.PublicarAsync("/api/v1/crm/tareas", ana.Token, new { terceroId = cliente, asunto = "Hoy local", fechaCompromiso = "2026-11-30" })).Propiedad("id")!;

        var antes = await e.ObtenerAsync("/api/v1/crm/pendientes", ana.Token);
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 6, 30, 0, TimeSpan.Zero); // 00:30 del 1 de diciembre en la sucursal
        var despues = await e.ObtenerAsync("/api/v1/crm/pendientes", ana.Token);
        var tarea = await e.ObtenerAsync($"/api/v1/crm/tareas/{id}", ana.Token);

        Assert.Equal("2026-11-30", antes.Cuerpo.GetProperty("fecha").GetString());
        Assert.Equal(1, antes.Cuerpo.GetProperty("paraHoy").GetInt32());
        Assert.Equal("2026-12-01", despues.Cuerpo.GetProperty("fecha").GetString());
        Assert.Equal(1, despues.Cuerpo.GetProperty("vencidas").GetInt32());
        Assert.Equal("vencida", tarea.Cuerpo.GetProperty("vencimiento").GetString());
        Assert.Equal("fecha_pasada", (await e.PublicarAsync("/api/v1/crm/tareas", ana.Token, new { terceroId = cliente, asunto = "Ayer local", fechaCompromiso = "2026-11-30" })).Codigo?.Split('.')[^1]);
    }

    [Fact(Timeout = 120_000)]
    public async Task P14_la_misma_clave_de_idempotencia_deja_una_fila_un_evento_y_la_misma_respuesta()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Idempotente");
        var cuerpo = new { terceroId = cliente, asunto = "Una sola vez", fechaCompromiso = e.Dia(1) };
        var clave = Guid.NewGuid().ToString();

        var uno = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/crm/tareas", ana.Token, cuerpo, clave);
        var dos = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/crm/tareas", ana.Token, cuerpo, clave);
        var distinto = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/crm/tareas", ana.Token, new { terceroId = cliente, asunto = "Otro cuerpo", fechaCompromiso = e.Dia(1) }, clave);

        Assert.Equal(HttpStatusCode.Created, uno.Estado);
        Assert.Equal(uno.Propiedad("id"), dos.Propiedad("id"));
        Assert.Equal("core.idempotencia.cuerpo_distinto", distinto.Codigo);
        Assert.Equal(1, await e.ContarAsync("crm_tarea"));
        Assert.Equal(1, await e.EventosAsync("crm.tarea.creada"));
    }

    [Fact(Timeout = 120_000)]
    public async Task P6_BR_CORE_001_una_interaccion_de_otra_empresa_no_se_abre_ni_sale_en_la_ficha_ni_en_la_lista()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Compartido Ficticio");
        _ = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "nota", resumen = "Nota propia" });
        var ajena = Guid.CreateVersion7();
        // Andamiaje: copia de la propia, con otra empresa (las llaves foraneas se apagan solo para sembrarla).
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; INSERT INTO crm_interaccion (id, empresa_id, sucursal_id, tercero_id, tipo, momento, resumen, creado_en, creado_por) "
            + $"SELECT UUID_TO_BIN('{ajena}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), sucursal_id, tercero_id, tipo, momento, 'Nota de otra empresa', creado_en, creado_por FROM crm_interaccion; SET FOREIGN_KEY_CHECKS = 1");
        Assert.Equal(2, await e.ContarAsync("crm_interaccion"));

        var abrir = await e.ObtenerAsync($"/api/v1/crm/interacciones/{ajena}", ana.Token);
        var lista = await e.ObtenerAsync($"/api/v1/crm/interacciones?terceroId={cliente}", ana.Token);
        var ficha = await e.ObtenerAsync($"/api/v1/ter/terceros/{cliente}/historial", ana.Token);

        Assert.Equal(HttpStatusCode.NotFound, abrir.Estado);
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.DoesNotContain("Nota de otra empresa", lista.Texto, StringComparison.Ordinal);
        Assert.Contains("Nota propia", ficha.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Nota de otra empresa", ficha.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 180_000)]
    public async Task P7_una_tarea_que_falla_al_avisar_se_cuenta_y_no_tapa_ni_a_su_lote_ni_a_las_siguientes()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente con Atrasos");
        var buena = await e.TareaOkAsync(ana, cliente, "Buena");
        // Un lote completo (200) que falla, mas antiguo que la tarea buena.
        await e.EjecutarAsync(
            "INSERT INTO crm_tarea (id, empresa_id, sucursal_id, tercero_id, asunto, responsable_id, fecha_compromiso, creado_en, creado_por) "
            + "WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 200) "
            + $"SELECT UUID_TO_BIN(UUID()), empresa_id, sucursal_id, tercero_id, 'FALLA', responsable_id, '{e.Dia(-5)}', creado_en, creado_por FROM crm_tarea CROSS JOIN n");
        await e.EjecutarAsync("CREATE TRIGGER crm_falla_de_prueba BEFORE UPDATE ON crm_tarea FOR EACH ROW IF OLD.asunto = 'FALLA' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'falla de prueba'; END IF");
        e.Reloj.Avanzar(TimeSpan.FromDays(1));

        var detalle = await e.EnOperacionAsync(s => s.GetRequiredService<RevisarTareasDeCrm>().EjecutarAsync(CancellationToken.None));

        Assert.StartsWith("1 tareas vencidas avisadas", detalle, StringComparison.Ordinal);
        Assert.EndsWith("; 200 con fallo", detalle, StringComparison.Ordinal);
        Assert.Equal(1, await e.ContarAsync("crm_tarea", $"id = UUID_TO_BIN('{buena}') AND vencida_avisada_para IS NOT NULL"));
        Assert.Equal(1, await e.EventosAsync("crm.tarea.vencida"));
    }

    [Fact(Timeout = 120_000)]
    public async Task P15_NFR_PRO_01_los_textos_de_resumen_asunto_y_resultado_no_van_a_la_bitacora_ni_al_registro_tecnico()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Confidencial");
        var resumen = "FRASE-RESUMEN-ZORRO-AZUL";
        var asunto = "FRASE-ASUNTO-LUNA-ROJA";
        var resultado = "FRASE-RESULTADO-NUBE-VERDE";

        var interaccion = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "queja", resumen, tarea = new { asunto, fechaCompromiso = e.Dia(2) } });
        var tareaId = interaccion.Cuerpo.GetProperty("tarea").GetProperty("id").GetString();
        _ = await e.ReemplazarAsync($"/api/v1/crm/tareas/{tareaId}", ana.Token, new { asunto = asunto + " CORREGIDO-NOCHE", version = 1 });
        _ = await e.PublicarAsync($"/api/v1/crm/tareas/{tareaId}/cerrar", ana.Token, new { resultado, version = 2 });
        _ = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "mal", resumen });

        var bitacora = await e.VolcarAsync("core_bitacora");
        Assert.Contains("crm_tarea", bitacora, StringComparison.Ordinal);
        foreach (var frase in new[] { resumen, asunto, resultado, "CORREGIDO-NOCHE" })
        {
            Assert.DoesNotContain(frase, bitacora, StringComparison.Ordinal);
            Assert.DoesNotContain(e.Registro.Lineas, l => l.Mensaje.Contains(frase, StringComparison.Ordinal) || (l.Excepcion?.ToString().Contains(frase, StringComparison.Ordinal) ?? false));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task P16_la_vista_unica_trae_interacciones_y_tareas_de_la_mas_reciente_a_la_mas_antigua_y_sin_permiso_la_seccion_no_viaja()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var lector = await e.UsuarioAsync("lector");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Historia");
        _ = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "llamada", resumen = "Primera llamada", momento = e.Reloj.Ahora.AddHours(-3) });
        e.Reloj.Avanzar(TimeSpan.FromHours(1));
        _ = await e.TareaOkAsync(ana, cliente, "Mandar lista", 1);
        e.Reloj.Avanzar(TimeSpan.FromHours(1));
        _ = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "nota", resumen = "Segunda nota", momento = e.Reloj.Ahora });

        var conPermiso = await e.ObtenerAsync($"/api/v1/ter/terceros/{cliente}/historial", ana.Token);
        var sinPermiso = await e.ObtenerAsync($"/api/v1/ter/terceros/{cliente}/historial", lector.Token);

        var crm = conPermiso.Cuerpo.GetProperty("secciones").EnumerateArray().Single(s => s.GetProperty("modulo").GetString() == "crm");
        Assert.Equal("Seguimiento", crm.GetProperty("titulo").GetString());
        var resumenes = crm.GetProperty("elementos").EnumerateArray().Select(x => x.GetProperty("resumen").GetString()).ToList();
        Assert.Equal(["Nota: Segunda nota", "Tarea: Mandar lista. Para el " + DateOnly.Parse(e.Dia(1)).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture), "Llamada: Primera llamada"], resumenes);
        Assert.DoesNotContain(sinPermiso.Cuerpo.GetProperty("secciones").EnumerateArray(), s => s.GetProperty("modulo").GetString() == "crm");
    }

    [Fact(Timeout = 180_000)]
    public async Task P16_BR_CORE_002_DEC_209_la_seccion_de_seguimiento_de_la_vista_unica_solo_trae_lo_de_la_sucursal_de_la_sesion()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente de Dos Sucursales");
        var beto = await e.UsuarioEnLaSegundaSucursalAsync("beto", EscenarioCrm.Registrar, PermisosDeTerceros.TerceroConsultar);
        var deLaPrimera = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "nota", resumen = "Nota de la primera", tarea = new { asunto = "Tarea de la primera", fechaCompromiso = e.Dia(1) } });
        var deLaSegunda = await e.DesdeLaSegundaAsync(HttpMethod.Post, "/api/v1/crm/interacciones", beto, new { terceroId = cliente, tipo = "nota", resumen = "Nota de la segunda", tarea = new { asunto = "Tarea de la segunda", fechaCompromiso = e.Dia(1) } });
        Assert.True(deLaPrimera.Estado == HttpStatusCode.Created, deLaPrimera.Texto);
        Assert.True(deLaSegunda.Estado == HttpStatusCode.Created, deLaSegunda.Texto);

        var primera = await e.ObtenerAsync($"/api/v1/ter/terceros/{cliente}/historial", ana.Token);
        var segunda = await e.DesdeLaSegundaAsync(HttpMethod.Get, $"/api/v1/ter/terceros/{cliente}/historial", beto);

        AssertSeccion(primera, "primera", "segunda");
        AssertSeccion(segunda, "segunda", "primera");

        static void AssertSeccion(RespuestaHttp vista, string propia, string ajena)
        {
            Assert.True(vista.Estado == HttpStatusCode.OK, vista.Texto);
            var crm = vista.Cuerpo.GetProperty("secciones").EnumerateArray().Single(s => s.GetProperty("modulo").GetString() == "crm");
            Assert.Equal(2, crm.GetProperty("total").GetInt32());
            var resumenes = crm.GetProperty("elementos").EnumerateArray().Select(x => x.GetProperty("resumen").GetString()!).ToList();
            Assert.Equal(2, resumenes.Count);
            Assert.All(resumenes, r => Assert.Contains("de la " + propia, r, StringComparison.Ordinal));
            Assert.DoesNotContain(resumenes, r => r.Contains("de la " + ajena, StringComparison.Ordinal));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task P17_N6_las_interacciones_no_se_editan_ni_se_borran_y_la_cuenta_de_operar_solo_declara_lo_permitido()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Historia Fija");
        var id = (await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "nota", resumen = "No se toca" })).Cuerpo.GetProperty("interaccion").GetProperty("id").GetString();

        var put = await e.ReemplazarAsync($"/api/v1/crm/interacciones/{id}", ana.Token, new { resumen = "Cambiado" });
        var delete = await e.EliminarAsync($"/api/v1/crm/interacciones/{id}", ana.Token);
        var deleteTarea = await e.EliminarAsync($"/api/v1/crm/tareas/{Guid.NewGuid()}", ana.Token);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, put.Estado);
        Assert.Equal("core.ruta.metodo_no_permitido", put.Codigo);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, delete.Estado);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, deleteTarea.Estado);
        var declaracion = Plataforma.Crm.Contratos.TablasDeCrm.Declaracion.Tablas;
        Assert.Equal(Plataforma.Compartido.Datos.OperacionesDeTabla.Leer | Plataforma.Compartido.Datos.OperacionesDeTabla.Insertar, declaracion.Single(t => t.Nombre == "crm_interaccion").Operaciones);
        Assert.DoesNotContain(declaracion, t => t.Operaciones.HasFlag(Plataforma.Compartido.Datos.OperacionesDeTabla.Borrar));
    }

    [Fact(Timeout = 120_000)]
    public async Task P18_BR_CRM_004_ningun_flujo_de_crm_cambia_filas_de_ter_ni_de_core_salvo_bitacora_e_idempotencia()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Intocable");
        var antes = new[] { await e.VolcarAsync("ter_tercero"), await e.VolcarAsync("ter_contacto"), await e.VolcarAsync("core_usuario"), await e.VolcarAsync("core_empresa"), await e.VolcarAsync("core_sucursal") };

        var interaccion = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "visita", resumen = "Visita a la bodega", tarea = new { asunto = "Cotizar", fechaCompromiso = e.Dia(1) } });
        var tarea = interaccion.Cuerpo.GetProperty("tarea").GetProperty("id").GetString();
        _ = await e.PublicarAsync($"/api/v1/crm/tareas/{tarea}/cerrar", ana.Token, new { resultado = "Listo", version = 1 });
        _ = await e.ObtenerAsync("/api/v1/crm/pendientes", ana.Token);
        e.Reloj.Avanzar(TimeSpan.FromDays(3));
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<RevisarTareasDeCrm>().EjecutarAsync(CancellationToken.None));

        var despues = new[] { await e.VolcarAsync("ter_tercero"), await e.VolcarAsync("ter_contacto"), await e.VolcarAsync("core_usuario"), await e.VolcarAsync("core_empresa"), await e.VolcarAsync("core_sucursal") };
        Assert.Equal(antes, despues);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CRM_interacciones_validaciones_contacto_del_tercero_publico_en_general_momento_futuro_campos_desconocidos_y_sin_permiso()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var sinNada = await e.UsuarioAsync("sinnada");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente con Contacto");
        var otro = await e.NuevoTerceroAsync(ana, "Otro Cliente");
        var contacto = (await e.PublicarAsync($"/api/v1/ter/terceros/{cliente}/contactos", ana.Token, new { nombre = "Marta Ficticia", telefono = "5550001111" })).Propiedad("id");
        var publico = await e.EnOperacionAsync(s => s.GetRequiredService<Plataforma.Terceros.Contratos.ITerceros>().PublicoEnGeneralAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None));

        var bien = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, contactoId = contacto, tipo = "llamada", resumen = "  Con contacto  " });
        Assert.Equal(HttpStatusCode.Created, bien.Estado);
        Assert.Equal("Marta Ficticia", bien.Cuerpo.GetProperty("interaccion").GetProperty("contacto").GetProperty("nombre").GetString());
        Assert.Equal("Con contacto", bien.Cuerpo.GetProperty("interaccion").GetProperty("resumen").GetString());
        Assert.Equal("crm.contacto.no_valido", (await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = otro, contactoId = contacto, tipo = "nota", resumen = "x" })).Codigo);
        Assert.Equal("crm.tercero.publico_general", (await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = publico.Id, tipo = "nota", resumen = "x" })).Codigo);
        Assert.Equal("crm.tercero.no_valido", (await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = Guid.NewGuid(), tipo = "nota", resumen = "x" })).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "nota", resumen = "x", momento = e.Reloj.Ahora.AddHours(2) })).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "carta", resumen = new string('x', 2001) })).Codigo);
        Assert.Equal("core.peticion_mal_formada", (await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = cliente, tipo = "nota", resumen = "x", empresaId = Guid.NewGuid() })).Codigo);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync("/api/v1/crm/interacciones", ana.Token)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/crm/interacciones?terceroId={Guid.NewGuid()}", ana.Token)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/crm/interacciones?terceroId={cliente}", sinNada.Token)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/crm/pendientes", sinNada.Token)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync("/api/v1/crm/interacciones", sinNada.Token, new { terceroId = cliente, tipo = "nota", resumen = "x" })).Estado);
        var filtrada = await e.ObtenerAsync($"/api/v1/crm/interacciones?terceroId={cliente}&tipo=llamada", ana.Token);
        Assert.Equal(1, filtrada.Cuerpo.GetProperty("total").GetInt32());
        var id = filtrada.Cuerpo.GetProperty("datos")[0].GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/crm/interacciones/{id}", ana.Token)).Estado);

        await e.EjecutarAsync($"INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en, version) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'crm', 0, UTC_TIMESTAMP(3), 1)");
        var deshabilitado = await e.ObtenerAsync("/api/v1/crm/pendientes", ana.Token);
        Assert.Equal(HttpStatusCode.Forbidden, deshabilitado.Estado);
        Assert.Equal("core.modulo.deshabilitado", deshabilitado.Codigo);
    }
}
