using System.Globalization;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Crm.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>Recordatorios por la bandeja de avisos (IT-502, SPEC-CRM-002 §6 punto 7, AC-CRM-08). Tipos y textos con literales propios (L4); datos ficticios.</summary>
public sealed class RecordatoriosPruebas(MySqlDesechable mysql) : PruebaDeCrm(mysql)
{
    private static Task<string> RevisarAsync(EscenarioDeSesion e) =>
        e.EnOperacionAsync(s => s.GetRequiredService<RevisarTareasDeCrm>().EjecutarAsync(CancellationToken.None));

    private static async Task DosVueltasAsync(EscenarioDeSesion e)
    {
        _ = await RevisarAsync(e);
        _ = await RevisarAsync(e);
    }

    private static Task<long> AvisosAsync(EscenarioDeSesion e, string tipo, string? enlace = null, Guid? usuario = null) =>
        e.ContarAsync(
            "core_aviso",
            $"tipo = '{tipo}'" + (enlace is null ? string.Empty : $" AND enlace_id = UUID_TO_BIN('{enlace}')")
            + (usuario is null ? string.Empty : $" AND destino_usuario_id = UUID_TO_BIN('{usuario}')"));

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_08_la_tarea_que_vence_hoy_avisa_una_sola_vez_a_su_responsable_y_otra_vez_al_vencer()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var beto = await e.VendedorAsync("beto");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Bandeja");
        var id = await e.TareaOkAsync(ana, cliente, "ASUNTO-RESERVADO", 0);

        await DosVueltasAsync(e);

        var deAna = await e.ObtenerAsync("/api/v1/core/avisos", ana.Token);
        Assert.Equal(HttpStatusCode.OK, deAna.Estado);
        var aviso = Assert.Single(deAna.Cuerpo.GetProperty("datos").EnumerateArray().ToArray());
        Assert.Equal("Tarea por vencer", aviso.GetProperty("titulo").GetString());
        Assert.DoesNotContain("ASUNTO-RESERVADO", deAna.Texto, StringComparison.Ordinal);
        Assert.Equal(1, await AvisosAsync(e, "crm.tarea.por_vencer", id, ana.Id));
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/core/avisos", beto.Token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, await AvisosAsync(e, "crm.tarea.vencida"));

        e.Reloj.Avanzar(TimeSpan.FromDays(1));
        await DosVueltasAsync(e);

        Assert.Equal(1, await AvisosAsync(e, "crm.tarea.vencida", id, ana.Id));
        Assert.Equal(1, await AvisosAsync(e, "crm.tarea.por_vencer"));
        Assert.Equal(2, await e.ContarAsync("core_aviso", "1 = 1"));
        Assert.Equal(1, (await e.ObtenerAsync($"/api/v1/crm/tareas/{id}", ana.Token)).Cuerpo.GetProperty("version").GetInt32());
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CRM_002_6_7_por_vencer_sigue_crm_recordatorio_dias_una_cerrada_no_avisa_y_cambiar_la_fecha_avisa_otra_vez()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Ventana");
        var manana = await e.TareaOkAsync(ana, cliente, "Mañana", 1);
        var pasado = await e.TareaOkAsync(ana, cliente, "Pasado mañana", 2);
        var cerrada = await e.TareaOkAsync(ana, cliente, "Cerrada", 0);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/crm/tareas/{cerrada}/cerrar", ana.Token, new { resultado = "Listo", version = 1 })).Estado);

        await DosVueltasAsync(e);

        Assert.Equal(1, await AvisosAsync(e, "crm.tarea.por_vencer", manana));
        Assert.Equal(0, await AvisosAsync(e, "crm.tarea.por_vencer", pasado));
        Assert.Equal(0, await AvisosAsync(e, "crm.tarea.por_vencer", cerrada));

        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"/api/v1/crm/tareas/{manana}", ana.Token, new { fechaCompromiso = e.Dia(0), version = 1 })).Estado);
        await DosVueltasAsync(e);

        Assert.Equal(2, await AvisosAsync(e, "crm.tarea.por_vencer", manana));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CRM_002_6_7_la_oportunidad_abierta_avisa_una_vez_por_vencer_y_otra_al_vencer_y_la_cerrada_o_sin_fecha_no()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorOpAsync("ana");
        var configurador = await e.ConfiguradorAsync("configurador");
        _ = await e.EtapasAsync(configurador);
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Embudo");
        var abierta = await e.OportunidadOkAsync(ana, cliente, "TITULO-RESERVADO");
        var sinFecha = await e.OportunidadOkAsync(ana, cliente, "Sin fecha");
        var ganada = await e.OportunidadOkAsync(ana, cliente, "Ganada");
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(EscenarioOportunidades.Ruta(ganada, "ganar"), ana.Token, new { version = 1 })).Estado);
        await e.EjecutarAsync($"UPDATE crm_oportunidad SET fecha_esperada = NULL WHERE id = UUID_TO_BIN('{sinFecha}')");

        // La fecha esperada es a 30 días: a 28 todavía no está por vencer; a 29 sí (un día antes, por omisión).
        e.Reloj.Avanzar(TimeSpan.FromDays(28));
        await DosVueltasAsync(e);
        Assert.Equal(0, await e.ContarAsync("core_aviso", "1 = 1"));

        e.Reloj.Avanzar(TimeSpan.FromDays(1));
        await DosVueltasAsync(e);
        Assert.Equal(1, await AvisosAsync(e, "crm.oportunidad.por_vencer", abierta, ana.Id));
        Assert.Equal(1, await e.ContarAsync("core_aviso", "1 = 1"));

        e.Reloj.Avanzar(TimeSpan.FromDays(2));
        await DosVueltasAsync(e);
        Assert.Equal(1, await AvisosAsync(e, "crm.oportunidad.vencida", abierta, ana.Id));
        Assert.Equal(2, await e.ContarAsync("core_aviso", "1 = 1"));
        Assert.Equal(0, await e.ContarAsync("core_aviso", "mensaje LIKE '%TITULO-RESERVADO%'"));
    }

    /// <summary>Todos leen todo hace dos días y la purga de CORE (con un día de plazo) lo borra.</summary>
    private static async Task LeerYPurgarAsync(EscenarioDeSesion e)
    {
        var haceDosDias = e.Reloj.Ahora.UtcDateTime.AddDays(-2).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        await e.EjecutarAsync($"INSERT INTO core_aviso_lectura (aviso_id, usuario_id, leido_en) SELECT id, destino_usuario_id, '{haceDosDias}' FROM core_aviso");
        await using (var alcance = e.Servicios.CreateAsyncScope())
        {
            _ = await alcance.ServiceProvider.GetRequiredService<PurgarAvisos>().EjecutarAsync(CancellationToken.None);
        }

        Assert.Equal(0, await e.ContarAsync("core_aviso", "1 = 1"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_08_ninguno_de_los_cuatro_avisos_se_repite_despues_de_que_se_purgan_los_leidos()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorOpAsync("ana");
        var configurador = await e.ConfiguradorAsync("configurador");
        _ = await e.EtapasAsync(configurador);
        var beto = await e.VendedorAsync("beto");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Purga");
        var tarea = await e.TareaOkAsync(beto, cliente, "Hoy", 0);
        var oportunidad = await e.OportunidadOkAsync(ana, cliente, "A treinta días");
        await e.EjecutarAsync(
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), id, 'empresa', UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '1', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'core.avisos.dias_leidos'");

        _ = await RevisarAsync(e);
        Assert.Equal(1, await AvisosAsync(e, "crm.tarea.por_vencer", tarea));
        await LeerYPurgarAsync(e);
        await DosVueltasAsync(e);
        Assert.Equal(0, await e.ContarAsync("core_aviso", "1 = 1"));

        e.Reloj.Avanzar(TimeSpan.FromDays(29));
        _ = await RevisarAsync(e);
        Assert.Equal(1, await AvisosAsync(e, "crm.tarea.vencida", tarea));
        Assert.Equal(1, await AvisosAsync(e, "crm.oportunidad.por_vencer", oportunidad));
        await LeerYPurgarAsync(e);
        await DosVueltasAsync(e);
        Assert.Equal(0, await e.ContarAsync("core_aviso", "1 = 1"));

        e.Reloj.Avanzar(TimeSpan.FromDays(2));
        _ = await RevisarAsync(e);
        Assert.Equal(1, await AvisosAsync(e, "crm.oportunidad.vencida", oportunidad));
        await LeerYPurgarAsync(e);
        await DosVueltasAsync(e);
        Assert.Equal(0, await e.ContarAsync("core_aviso", "1 = 1"));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CORE_003_8_si_el_aviso_no_se_guarda_la_tarea_no_queda_marcada_ni_sale_el_evento_y_la_siguiente_vuelta_lo_recupera()
    {
        using var e = await EscenarioAsync();
        var ana = await e.VendedorAsync("ana");
        var cliente = await e.NuevoTerceroAsync(ana, "Cliente Falla");
        var id = await e.TareaOkAsync(ana, cliente, "Vencerá", 0);
        await e.EjecutarAsync("CREATE TRIGGER crm_aviso_de_prueba BEFORE INSERT ON core_aviso FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'falla de prueba'");
        e.Reloj.Avanzar(TimeSpan.FromDays(1));

        var detalle = await RevisarAsync(e);

        Assert.EndsWith("; 1 con fallo", detalle, StringComparison.Ordinal);
        Assert.Equal(0, await e.ContarAsync("crm_tarea", $"id = UUID_TO_BIN('{id}') AND vencida_avisada_para IS NOT NULL"));
        Assert.Equal(0, await e.EventosAsync("crm.tarea.vencida"));

        await e.EjecutarAsync("DROP TRIGGER crm_aviso_de_prueba");
        await DosVueltasAsync(e);

        Assert.Equal(1, await AvisosAsync(e, "crm.tarea.vencida", id, ana.Id));
        Assert.Equal(1, await e.EventosAsync("crm.tarea.vencida"));
    }
}
