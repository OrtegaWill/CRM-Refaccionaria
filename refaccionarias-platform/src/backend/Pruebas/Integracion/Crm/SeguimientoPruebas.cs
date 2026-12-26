using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Crm.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>SPEC-CRM-001 §6.1 puntos 2, 5 y 12 (IT-060 parte 2): cotizaciones por seguir, relacionado, indicadores y tarea automática. Los nombres del contrato van escritos aquí (L4).</summary>
public sealed class SeguimientoPruebas(MySqlDesechable mysql) : PruebaDeCrm(mysql)
{
    private const string Seguimiento = "/api/v1/crm/seguimiento";

    private static async Task<UsuarioCrm> VendedorConCotizacionesAsync(EscenarioDeSesion e, string nombre) => await e.UsuarioAsync(nombre, EscenarioCrm.Registrar, EscenarioCrm.CotizacionCrear);

    private static Task<long> TareasAutomaticasAsync(EscenarioDeSesion e, string where = "1 = 1") => e.ContarAsync("crm_tarea", "origen = 'automatica' AND " + where);

    private static Task CorrerAsync(EscenarioDeSesion e) => e.EnOperacionAsync(s => s.GetRequiredService<RevisarTareasDeCrm>().EjecutarAsync(CancellationToken.None));

    [Fact(Timeout = 180_000)]
    public async Task P2_AC_CRM_02_CP_CRM_02_la_cotizacion_que_vence_manana_sin_seguimiento_sale_por_vencer_y_tras_una_interaccion_la_muestra_y_sigue_en_la_lista()
    {
        using var e = await EscenarioAsync();
        var m = await e.ConVentasAsync(vigenciaDias: 1);
        var ana = await VendedorConCotizacionesAsync(e, "ana");
        var (id, folio) = await e.CotizarAsync(m, ana.Token);

        var antes = await e.ObtenerAsync($"{Seguimiento}?vista=porVencer", ana.Token);
        _ = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = m.Cliente, tipo = "llamada", resumen = "Se le llamó por la cotización", relacionado = new { tipo = "ven.cotizacion", id } });
        var despues = await e.ObtenerAsync($"{Seguimiento}?vista=porVencer", ana.Token);

        Assert.Equal(HttpStatusCode.OK, antes.Estado);
        Assert.Equal("ven.cotizacion", antes.Cuerpo.GetProperty("tipo").GetString());
        Assert.Equal(1, antes.Cuerpo.GetProperty("total").GetInt32());
        var fila = antes.Cuerpo.GetProperty("datos")[0];
        Assert.Equal(folio, fila.GetProperty("folio").GetString());
        Assert.True(fila.GetProperty("porVencer").GetBoolean());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, fila.GetProperty("ultimaInteraccion").ValueKind);
        Assert.Equal(e.Dia(1), fila.GetProperty("vigenteHasta").GetString());
        Assert.Equal(1, despues.Cuerpo.GetProperty("total").GetInt32());
        var conInteraccion = despues.Cuerpo.GetProperty("datos")[0];
        Assert.Equal("llamada", conInteraccion.GetProperty("ultimaInteraccion").GetProperty("tipo").GetString());
        Assert.Equal(ana.Id.ToString(), conInteraccion.GetProperty("ultimaInteraccion").GetProperty("autor").GetProperty("id").GetString());
        var pendientes = await e.ObtenerAsync("/api/v1/crm/pendientes", ana.Token);
        Assert.Equal(1, pendientes.Cuerpo.GetProperty("documentos")[0].GetProperty("porVencer").GetInt32());
    }

    [Fact(Timeout = 180_000)]
    public async Task Diseno_2026_12_la_vista_todos_junta_las_abiertas_y_las_vencidas_y_deja_fuera_las_cerradas()
    {
        using var e = await EscenarioAsync();
        var m = await e.ConVentasAsync();
        var ana = await VendedorConCotizacionesAsync(e, "ana");
        var (abierta, _) = await e.CotizarAsync(m, ana.Token);
        var (vencida, _) = await e.CotizarAsync(m, ana.Token);
        var (convertida, _) = await e.CotizarAsync(m, ana.Token);
        await e.FijarCotizacionAsync(abierta, 5);
        await e.FijarCotizacionAsync(vencida, -2, "vencida");
        await e.FijarCotizacionAsync(convertida, 5, "convertida");

        var abiertos = await e.ObtenerAsync(Seguimiento, ana.Token);
        var vencidos = await e.ObtenerAsync($"{Seguimiento}?vista=vencidos", ana.Token);
        var todos = await e.ObtenerAsync($"{Seguimiento}?vista=todos", ana.Token);

        Assert.Equal([abierta], abiertos.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("id").GetString()));
        Assert.Equal([vencida], vencidos.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("id").GetString()));
        Assert.Equal(HttpStatusCode.OK, todos.Estado);
        Assert.Equal("todos", todos.Cuerpo.GetProperty("vista").GetString());
        Assert.Equal(2, todos.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(
            new[] { abierta, vencida }.Order(),
            todos.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("id").GetString()!).Order());
    }

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private static int _folioDeTaller;

    /// <summary>Un presupuesto de taller rechazado, enviado por <paramref name="quien"/> (como en <c>SeguimientoDeTallerPruebas</c>).</summary>
    private static async Task<string> PresupuestoRechazadoAsync(EscenarioDeSesion e, string cliente, Guid quien, int vigenciaEnDias)
    {
        var orden = Guid.NewGuid();
        var folio = Interlocked.Increment(ref _folioDeTaller) + 500;
        await e.EjecutarAsync(
            "INSERT INTO tal_orden (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, estado, estado_desde, cliente_id, cliente_nombre, unidad_id, unidad_tipo_id, unidad_identificador, "
            + $"unidad_descripcion, motivo_ingreso, asesor_id, entregada_en, creado_en) VALUES ({B(orden)}, {B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}, 'T', {folio}, 'T{folio}', 'rechazada', "
            + $"UTC_TIMESTAMP(3), {B(Guid.Parse(cliente))}, 'Cliente Ficticio Taller', {B(Guid.NewGuid())}, {B(Guid.NewGuid())}, 'U-{folio}', 'Unidad ficticia', 'Motivo ficticio', {B(quien)}, NULL, UTC_TIMESTAMP(3))");
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO tal_presupuesto (id, empresa_id, sucursal_id, orden_id, version_numero, es_complementario, estado, vigente_hasta, moneda, precios_con_impuesto, total, huella, enviado_en, enviado_por, creado_en) VALUES ("
            + $"{B(id)}, {B(EscenarioDeSesion.EmpresaId)}, {B(EscenarioDeSesion.SucursalId)}, {B(orden)}, 1, 0, 'rechazado', '{e.Dia(vigenciaEnDias)}', 'MXN', 1, 550, REPEAT('a', 64), UTC_TIMESTAMP(3), {B(quien)}, UTC_TIMESTAMP(3))");
        return id.ToString();
    }

    [Fact(Timeout = 240_000)]
    public async Task DEC_320_a_tipo_todos_junta_cotizaciones_y_presupuestos_por_vigencia_pagina_sobre_la_suma_y_cada_fila_trae_lo_de_su_tipo()
    {
        using var e = await EscenarioAsync();
        var m = await e.ConVentasAsync();
        var ana = await e.UsuarioAsync("ana", EscenarioCrm.Registrar, EscenarioCrm.CotizacionCrear, "tal.presupuesto.elaborar");
        var (cotizacion, _) = await e.CotizarAsync(m, ana.Token);
        var presupuesto = await PresupuestoRechazadoAsync(e, m.Cliente.ToString(), ana.Id, 1);
        _ = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = m.Cliente, tipo = "llamada", resumen = "Se le llamó por el presupuesto", relacionado = new { tipo = "tal.presupuesto", id = Guid.Parse(presupuesto) } });

        var todos = await e.ObtenerAsync($"{Seguimiento}?tipo=todos", ana.Token);
        var segunda = await e.ObtenerAsync($"{Seguimiento}?tipo=todos&pagina=2&tamano=1", ana.Token);
        var soloCotizaciones = await e.ObtenerAsync($"{Seguimiento}?tipo=ven.cotizacion", ana.Token);

        Assert.True(todos.Estado == HttpStatusCode.OK, todos.Estado + " " + todos.Texto);
        Assert.Equal("todos", todos.Cuerpo.GetProperty("tipo").GetString());
        Assert.Equal(2, todos.Cuerpo.GetProperty("total").GetInt32());
        var filas = todos.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        // El presupuesto vence mañana y la cotización en 30 días: primero el presupuesto.
        Assert.Equal([presupuesto, cotizacion], filas.Select(f => f.GetProperty("id").GetString()));
        Assert.Equal(["tal.presupuesto", "ven.cotizacion"], filas.Select(f => f.GetProperty("tipo").GetString()));
        Assert.Equal("llamada", filas[0].GetProperty("ultimaInteraccion").GetProperty("tipo").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, filas[1].GetProperty("ultimaInteraccion").ValueKind);
        Assert.Equal(2, segunda.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal([cotizacion], segunda.Cuerpo.GetProperty("datos").EnumerateArray().Select(f => f.GetProperty("id").GetString()));
        Assert.Equal("ven.cotizacion", soloCotizaciones.Cuerpo.GetProperty("tipo").GetString());
        Assert.Equal(1, soloCotizaciones.Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 180_000)]
    public async Task P3_AC_CRM_03_sin_modulos_de_documentos_el_seguimiento_responde_200_sin_fuentes()
    {
        using var e = await EscenarioAsync();
        await e.EjecutarAsync($"INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en, version) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'ven', 0, UTC_TIMESTAMP(3), 1)");
        var ana = await e.VendedorAsync("ana");

        var r = await e.ObtenerAsync(Seguimiento, ana.Token);
        var pendientes = await e.ObtenerAsync("/api/v1/crm/pendientes", ana.Token);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(0, r.Cuerpo.GetProperty("fuentes").GetArrayLength());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, r.Cuerpo.GetProperty("tipo").ValueKind);
        Assert.Equal(0, r.Cuerpo.GetProperty("datos").GetArrayLength());
        Assert.Equal(0, pendientes.Cuerpo.GetProperty("documentos").GetArrayLength());
        Assert.Equal("core.datos_invalidos", (await e.ObtenerAsync(Seguimiento + "?tipo=ven.cotizacion", ana.Token)).Codigo);
    }

    [Fact(Timeout = 180_000)]
    public async Task P6_parte_2_nadie_ve_por_crm_una_cotizacion_que_ven_le_negaria_vendedor_supervisor_y_direccion()
    {
        using var e = await EscenarioAsync();
        var m = await e.ConVentasAsync();
        var ana = await VendedorConCotizacionesAsync(e, "ana");
        var beto = await VendedorConCotizacionesAsync(e, "beto");
        var sinVen = await e.UsuarioAsync("sinven", EscenarioCrm.Registrar);
        var soloCrmTodas = await e.UsuarioAsync("gerentecrm", EscenarioCrm.Registrar, EscenarioCrm.TodasLasTareas, EscenarioCrm.CotizacionCrear);
        var supervisor = await e.UsuarioAsync("supervisorcrm", EscenarioCrm.Registrar, EscenarioCrm.TodasLasTareas, EscenarioCrm.CotizacionCrear, EscenarioCrm.CotizacionTodas);
        var direccion = await e.UsuarioAsync("direccion", EscenarioCrm.TodasLasTareas, EscenarioCrm.CotizacionTodas);
        _ = await e.CotizarAsync(m, ana.Token);
        _ = await e.CotizarAsync(m, beto.Token);

        int Total(RespuestaHttp r) => r.Cuerpo.GetProperty("total").GetInt32();
        Assert.Equal(1, Total(await e.ObtenerAsync(Seguimiento, ana.Token)));
        Assert.Equal(0, (await e.ObtenerAsync(Seguimiento, sinVen.Token)).Cuerpo.GetProperty("fuentes").GetArrayLength());
        var delGerenteCrm = await e.ObtenerAsync(Seguimiento, soloCrmTodas.Token);
        Assert.Equal(1, delGerenteCrm.Cuerpo.GetProperty("fuentes").GetArrayLength());
        Assert.Equal(0, Total(delGerenteCrm));
        Assert.Equal(2, Total(await e.ObtenerAsync(Seguimiento, supervisor.Token)));
        Assert.Equal(1, Total(await e.ObtenerAsync($"{Seguimiento}?responsableId={beto.Id}", supervisor.Token)));
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"{Seguimiento}?responsableId={beto.Id}", ana.Token)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"{Seguimiento}?responsableId={beto.Id}", soloCrmTodas.Token)).Estado);
        Assert.Equal(0, (await e.ObtenerAsync(Seguimiento, direccion.Token)).Cuerpo.GetProperty("fuentes").GetArrayLength());
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/crm/indicadores?desde=" + e.Dia(-1) + "&hasta=" + e.Dia(0), ana.Token)).Estado);
        var indicadores = await e.ObtenerAsync("/api/v1/crm/indicadores?desde=" + e.Dia(-1) + "&hasta=" + e.Dia(0), direccion.Token);
        Assert.Equal(HttpStatusCode.OK, indicadores.Estado);
        Assert.Equal("ven.cotizacion", indicadores.Cuerpo.GetProperty("documentos")[0].GetProperty("tipo").GetString());
        var sinPermisoDeVen = await e.ObtenerAsync("/api/v1/crm/indicadores?desde=" + e.Dia(-1) + "&hasta=" + e.Dia(0), soloCrmTodas.Token);
        Assert.Equal(0, sinPermisoDeVen.Cuerpo.GetProperty("documentos").GetArrayLength());
        var relacionadoAjeno = await e.PublicarAsync("/api/v1/crm/interacciones", soloCrmTodas.Token, new { terceroId = m.Cliente, tipo = "nota", resumen = "x", relacionado = new { tipo = "ven.cotizacion", id = Guid.NewGuid() } });
        Assert.Equal("crm.relacionado.no_valido", relacionadoAjeno.Codigo);
    }

    [Fact(Timeout = 180_000)]
    public async Task P9_BR_CRM_004_relacionado_de_otro_tercero_de_otro_vendedor_inexistente_o_con_ven_deshabilitado_da_el_mismo_422_y_el_mismo_mensaje()
    {
        using var e = await EscenarioAsync();
        var m = await e.ConVentasAsync();
        var ana = await VendedorConCotizacionesAsync(e, "ana");
        var beto = await VendedorConCotizacionesAsync(e, "beto");
        var otroCliente = await e.ClienteAsync(m.T, "Otro Cliente Ficticio");
        var (suya, folio) = await e.CotizarAsync(m, ana.Token);
        var (deBeto, _) = await e.CotizarAsync(m, beto.Token);
        object Cuerpo(string terceroId, string cotizacion) => new { terceroId, tipo = "nota", resumen = "Con documento", relacionado = new { tipo = "ven.cotizacion", id = cotizacion } };

        var bien = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, Cuerpo(m.Cliente, suya));
        var tarea = await e.PublicarAsync("/api/v1/crm/tareas", ana.Token, new { terceroId = m.Cliente, asunto = "Dar seguimiento", fechaCompromiso = e.Dia(2), relacionado = new { tipo = "ven.cotizacion", id = suya } });
        var deOtroTercero = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, Cuerpo(otroCliente, suya));
        var deOtroVendedor = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, Cuerpo(m.Cliente, deBeto));
        var inexistente = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, Cuerpo(m.Cliente, Guid.NewGuid().ToString()));
        var tipoDesconocido = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = m.Cliente, tipo = "nota", resumen = "x", relacionado = new { tipo = "ven.otra", id = suya } });
        await e.EjecutarAsync($"INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en, version) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'ven', 0, UTC_TIMESTAMP(3), 1)");
        var sinVen = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, Cuerpo(m.Cliente, suya));

        Assert.Equal(HttpStatusCode.Created, bien.Estado);
        Assert.Equal(folio, bien.Cuerpo.GetProperty("interaccion").GetProperty("relacionado").GetProperty("folio").GetString());
        Assert.Equal(HttpStatusCode.Created, tarea.Estado);
        Assert.Equal(folio, tarea.Cuerpo.GetProperty("relacionado").GetProperty("folio").GetString());
        var malas = new[] { deOtroTercero, deOtroVendedor, inexistente, tipoDesconocido, sinVen };
        Assert.All(malas, r => Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado));
        Assert.All(malas, r => Assert.Equal("crm.relacionado.no_valido", r.Codigo));
        Assert.Single(malas.Select(r => r.Propiedad("mensaje")).Distinct());
    }

    [Fact(Timeout = 240_000)]
    public async Task P11_N1_la_tarea_automatica_nace_apagada_con_el_interruptor_crea_una_por_cotizacion_sin_seguimiento_dos_vueltas_a_la_vez_dejan_una_y_convertir_o_perder_la_cierra_vencer_no()
    {
        using var e = await EscenarioAsync();
        var m = await e.ConVentasAsync();
        var ana = await VendedorConCotizacionesAsync(e, "ana");
        var (conInteraccion, _) = await e.CotizarAsync(m, ana.Token);
        var (primera, folio) = await e.CotizarAsync(m, ana.Token);
        var (segunda, _) = await e.CotizarAsync(m, ana.Token);
        var (lejana, _) = await e.CotizarAsync(m, ana.Token);
        await e.FijarCotizacionAsync(conInteraccion, 1);
        await e.FijarCotizacionAsync(primera, 1);
        await e.FijarCotizacionAsync(segunda, 0);
        _ = await e.PublicarAsync("/api/v1/crm/interacciones", ana.Token, new { terceroId = m.Cliente, tipo = "nota", resumen = "Ya se atendió", relacionado = new { tipo = "ven.cotizacion", id = conInteraccion } });

        await CorrerAsync(e);
        Assert.Equal(0, await TareasAutomaticasAsync(e));

        await e.InterruptorAsync(m.T.Admin, true);
        await Task.WhenAll(CorrerAsync(e), CorrerAsync(e));
        await CorrerAsync(e);

        Assert.Equal(2, await TareasAutomaticasAsync(e));
        Assert.Equal(1, await TareasAutomaticasAsync(e, $"origen_clave = 'ven.cotizacion.por_vencer:{primera}:{e.Dia(1)}'"));
        var tareas = await e.ObtenerAsync("/api/v1/crm/tareas", ana.Token);
        var delPrimera = tareas.Cuerpo.GetProperty("datos").EnumerateArray().Single(t => t.GetProperty("relacionado").GetProperty("id").GetString() == primera);
        Assert.Equal($"Dar seguimiento a {folio}: vence el {DateOnly.Parse(e.Dia(1)):dd/MM/yyyy}", delPrimera.GetProperty("asunto").GetString());
        Assert.Equal("automatica", delPrimera.GetProperty("origen").GetString());
        Assert.Equal(e.Dia(1), delPrimera.GetProperty("fechaCompromiso").GetString());

        // Convertir cierra la tarea con su resultado; vencer no.
        await e.FijarCotizacionAsync(primera, 1, "convertida");
        await e.FijarCotizacionAsync(segunda, -1, "vencida");
        await e.InterruptorAsync(m.T.Admin, false);
        await CorrerAsync(e);
        Assert.Equal(1, await e.ContarAsync("crm_tarea", "estado = 'cerrada' AND origen = 'automatica'"));
        Assert.Equal($"{folio} quedó convertida.", await e.ConsultarEscalarAsync<string>("SELECT resultado FROM crm_tarea WHERE estado = 'cerrada'"));
        Assert.Equal(1, await e.ContarAsync("crm_tarea", "estado = 'abierta' AND origen = 'automatica'"));
        Assert.Equal(1, await e.EventosAsync("crm.tarea.cerrada"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'crm_tarea' AND accion = 'cierre'"));
        await e.FijarCotizacionAsync(lejana, 20);
        await CorrerAsync(e);
        Assert.Equal(2, await TareasAutomaticasAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task P12_FR_CRM_014_los_indicadores_cuentan_convertidas_vencidas_perdidas_y_la_vencida_marcada_perdida_el_mes_siguiente_no_cambia_de_mes_y_un_periodo_sin_cierres_da_null()
    {
        using var e = await EscenarioAsync();
        var m = await e.ConVentasAsync();
        var gerente = await e.UsuarioAsync("gerente", EscenarioCrm.Registrar, EscenarioCrm.TodasLasTareas, EscenarioCrm.CotizacionCrear, EscenarioCrm.CotizacionTodas);
        // El reloj del escenario está en 2026-11-30 12:00 UTC (zona UTC): el periodo es noviembre; el mes siguiente, diciembre.
        async Task<string> NuevaAsync() => (await e.CotizarAsync(m, gerente.Token)).Id;
        var convertida = await NuevaAsync();
        var vencida = await NuevaAsync();
        var aunAbierta = await NuevaAsync();
        var perdida = await NuevaAsync();
        var vencidaLuegoPerdida = await NuevaAsync();
        var deOtroMes = await NuevaAsync();
        await e.FijarCotizacionAsync(convertida, 5, "convertida", "2026-11-12 10:00:00.000");
        await e.FijarCotizacionAsync(vencida, -10, "vencida");
        await e.FijarCotizacionAsync(aunAbierta, -3, "abierta");
        await e.FijarCotizacionAsync(perdida, 20, "perdida", "2026-11-20 09:00:00.000");
        await e.FijarCotizacionAsync(vencidaLuegoPerdida, -20, "perdida", "2026-12-05 09:00:00.000");
        await e.FijarCotizacionAsync(deOtroMes, 30, "convertida", "2026-10-15 10:00:00.000");

        var noviembre = await e.ObtenerAsync("/api/v1/crm/indicadores?desde=2026-11-01&hasta=2026-11-30", gerente.Token);
        var diciembre = await e.ObtenerAsync("/api/v1/crm/indicadores?desde=2026-12-01&hasta=2026-12-31", gerente.Token);
        var octubre = await e.ObtenerAsync("/api/v1/crm/indicadores?desde=2026-10-01&hasta=2026-10-31", gerente.Token);

        var nov = noviembre.Cuerpo.GetProperty("documentos")[0];
        Assert.Equal(1, nov.GetProperty("convertidas").GetInt32());
        Assert.Equal(2, nov.GetProperty("vencidas").GetInt32());
        Assert.Equal(2, nov.GetProperty("perdidas").GetInt32());
        Assert.Equal(5, nov.GetProperty("cerradas").GetInt32());
        Assert.Equal(20.00m, nov.GetProperty("conversion").GetDecimal());
        var dic = diciembre.Cuerpo.GetProperty("documentos")[0];
        Assert.Equal(0, dic.GetProperty("cerradas").GetInt32());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, dic.GetProperty("conversion").ValueKind);
        var oct = octubre.Cuerpo.GetProperty("documentos")[0];
        Assert.Equal(1, oct.GetProperty("convertidas").GetInt32());
        Assert.Equal(100.00m, oct.GetProperty("conversion").GetDecimal());
        Assert.Equal("UTC", noviembre.Cuerpo.GetProperty("periodo").GetProperty("zona").GetString());
        Assert.Equal("core.datos_invalidos", (await e.ObtenerAsync("/api/v1/crm/indicadores?desde=2026-01-01&hasta=2027-12-31", gerente.Token)).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.ObtenerAsync("/api/v1/crm/indicadores?desde=2026-11-01", gerente.Token)).Codigo);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync("/api/v1/crm/indicadores?desde=ayer&hasta=hoy", gerente.Token)).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task P16_CP_TER_52_si_la_seccion_de_crm_falla_la_vista_unica_entrega_las_demas()
    {
        using var e = await EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, EscenarioCrm.Ajustes,
            servicios: s =>
            {
                var real = s.Single(d => d.ServiceType == typeof(ISeccionHistorialTercero) && d.ImplementationType == typeof(HistorialDeSeguimiento));
                _ = s.Remove(real);
                s.AddScoped<ISeccionHistorialTercero, SeccionDeCrmQueFalla>();
            });
        var m = await e.ConVentasAsync();
        var ana = await VendedorConCotizacionesAsync(e, "ana");
        _ = await e.CotizarAsync(m, ana.Token);

        var vista = await e.ObtenerAsync($"/api/v1/ter/terceros/{m.Cliente}/historial", ana.Token);

        Assert.Equal(HttpStatusCode.OK, vista.Estado);
        var secciones = vista.Cuerpo.GetProperty("secciones").EnumerateArray().ToList();
        Assert.Equal("no-disponible", secciones.Single(s => s.GetProperty("modulo").GetString() == "crm").GetProperty("error").GetString());
        var cotizaciones = secciones.Single(s => s.GetProperty("modulo").GetString() == "ven");
        Assert.Equal(1, cotizaciones.GetProperty("total").GetInt32());
    }

    private sealed class SeccionDeCrmQueFalla : ISeccionHistorialTercero
    {
        public string Modulo => "crm";

        public string Titulo => "Seguimiento";

        public string PermisoRequerido => Plataforma.Crm.Contratos.PermisosDeCrm.ActividadRegistrar;

        public Task<PaginaDeSeccion> ObtenerAsync(Guid empresaId, Guid terceroId, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, int tamano, CancellationToken cancelacion) =>
            throw new InvalidOperationException("Falla de prueba de CRM.");
    }
}
