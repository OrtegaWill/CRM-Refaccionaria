using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-683 (SPEC-SYN-005 §4, §8 y §11; ADR-015 puntos 1 y 9; AC-V2-37): la conciliación mínima de una emergencia en el central y la orden
/// <c>reanudarVenta</c> hasta la sucursal. La emergencia <c>conciliando</c> se prepara abriéndola y cambiando su estado con SQL (pedir el cierre es de
/// otra ficha). Central y sucursal en dos bases. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class ConciliacionDeEmergenciaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    /// <summary>Participante de prueba: cuenta las llamadas, puede dar diferencias o fallar al verificar (un paro tras el paso 3).</summary>
    private sealed class ParticipanteFalso : IParticipanteDeConciliacionDeEmergencia
    {
        private int _cerrar;
        private int _entregar;
        private int _verificar;

        public string Modulo => "prueba";

        public int Cerrar => _cerrar;

        public int Entregar => _entregar;

        public int Verificar => _verificar;

        public List<DiferenciaDeConciliacion> Diferencias { get; } = [];

        public bool FallarAlVerificar { get; set; }

        public Task CerrarAsync(EmergenciaEnConciliacion emergencia, CancellationToken cancelacion)
        {
            _ = Interlocked.Increment(ref _cerrar);
            return Task.CompletedTask;
        }

        public Task EntregarAsync(EmergenciaEnConciliacion emergencia, CancellationToken cancelacion)
        {
            _ = Interlocked.Increment(ref _entregar);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<DiferenciaDeConciliacion>> VerificarAsync(EmergenciaEnConciliacion emergencia, CancellationToken cancelacion)
        {
            _ = Interlocked.Increment(ref _verificar);
            return FallarAlVerificar
                ? throw new InvalidOperationException("paro simulado tras el paso 3")
                : Task.FromResult<IReadOnlyList<DiferenciaDeConciliacion>>([.. Diferencias]);
        }
    }

    private Task<SucursalEnlazada> EnlazadaAsync(ParticipanteFalso? participante = null) => SucursalEnlazada.CrearAsync(
        MySql, RutaDeMigracionesDelProducto, serviciosCentral: participante is null ? null : s => s.AddSingleton<IParticipanteDeConciliacionDeEmergencia>(participante));

    /// <summary>Abre la emergencia (parámetro ficticio de 30 minutos) y la deja en <c>conciliando</c> con SQL.</summary>
    private static async Task<EmergenciaDto> ConciliandoAsync(SucursalEnlazada e)
    {
        _ = await e.Central.EjecutarSqlAsync(
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), id, 'sucursal', {Bin(EscenarioDeSesion.SucursalId)}, '30', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'syn.emergencia.minutos_sin_latido'");
        e.Central.Reloj.Avanzar(TimeSpan.FromMinutes(31));
        EmergenciaDto abierta;
        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            var r = await alcance.ServiceProvider.GetRequiredService<AbrirEmergencia>()
                .EjecutarAsync(EscenarioCentral.Sesion, EscenarioDeSesion.SucursalId, "Servidor sin respuesta (prueba ficticia)", CancellationToken.None);
            Assert.True(r.EsCorrecto, r.Error?.Codigo);
            abierta = r.Valor;
        }

        _ = await e.Central.EjecutarSqlAsync($"UPDATE syn_emergencia SET estado = 'conciliando' WHERE id = {Bin(abierta.Id)}");
        return abierta;
    }

    /// <summary>Pasos 1 a 4 ya completados (una conciliación que llegó hasta la verificación).</summary>
    private static Task<int> PasosHechosAsync(SucursalEnlazada e, Guid emergenciaId) => e.Central.EjecutarSqlAsync(
        "INSERT INTO syn_emergencia_paso (id, empresa_id, sucursal_id, emergencia_id, paso, estado, inicio, fin, creado_en) "
        + $"SELECT UUID_TO_BIN(UUID()), empresa_id, sucursal_id, id, n.p, 'completado', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM syn_emergencia "
        + $"JOIN (SELECT 1 AS p UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4) n WHERE id = {Bin(emergenciaId)}");

    private static async Task<VueltaDeConciliacionDeEmergencia> ConciliarAsync(SucursalEnlazada e)
    {
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<ConciliarEmergencia>().EjecutarAsync(EscenarioDeSesion.SucursalId, CancellationToken.None);
    }

    /// <summary>Un latido de la sucursal un minuto después (el paso 2 pide uno posterior al paso 1).</summary>
    private static async Task LatidoNuevoAsync(SucursalEnlazada e)
    {
        e.Central.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());
    }

    private static Task<VueltaDeCambios> OrdenesAsync(SucursalEnlazada e) =>
        e.EnAlcanceAsync(s => s.GetRequiredService<EjecutarOrdenesDelCentral>().EjecutarAsync(CancellationToken.None));

    private static Task<bool> SuspendidaAsync(SucursalEnlazada e) => e.EnAlcanceAsync(s => s.GetRequiredService<IEmergenciaDeLaSucursal>()
        .SuspendidaAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, CancellationToken.None));

    private static Task<long> ReanudarAsync(SucursalEnlazada e) => e.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'reanudarVenta'");

    private static Task<long> CierresAsync(SucursalEnlazada e) => e.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'emergencia' AND accion = 'cerrar'");

    private static Task<long> PasoAsync(SucursalEnlazada e, int paso, string estado) =>
        e.EnCentralAsync($"SELECT COUNT(*) FROM syn_emergencia_paso WHERE paso = {paso} AND estado = '{estado}'");

    private static async Task<string?> DetalleAsync(SucursalEnlazada e, int paso) =>
        await e.Central.EscalarAsync($"SELECT detalle FROM syn_emergencia_paso WHERE paso = {paso}") as string;

    [Fact(Timeout = 180_000)]
    public async Task IT683_1_sin_participantes_cierra_y_reabre_la_venta_y_repetir_la_vuelta_no_duplica_AC_V2_37()
    {
        await using var e = await EnlazadaAsync();
        var abierta = await ConciliandoAsync(e);
        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());
        Assert.Equal(VueltaDeCambios.Aplicados, await OrdenesAsync(e));
        Assert.True(await SuspendidaAsync(e));

        // Paso 1 hecho; el paso 2 espera un latido posterior y no hay orden aún.
        Assert.Equal(VueltaDeConciliacionDeEmergencia.Esperando, await ConciliarAsync(e));
        Assert.Equal(1, await PasoAsync(e, 1, "completado"));
        Assert.Equal(1, await PasoAsync(e, 2, "enCurso"));
        Assert.Equal("esperando un latido posterior al paso 1", await DetalleAsync(e, 2));
        Assert.Equal(0, await ReanudarAsync(e));

        await LatidoNuevoAsync(e);
        Assert.Equal(VueltaDeConciliacionDeEmergencia.Cerrada, await ConciliarAsync(e));
        Assert.Equal(1, await e.EnCentralAsync(
            $"SELECT COUNT(*) FROM syn_emergencia WHERE id = {Bin(abierta.Id)} AND estado = 'cerrada' AND cerrada_en IS NOT NULL AND resultado_verificacion = 'sin_diferencias'"));
        Assert.Equal(5, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_emergencia_paso WHERE estado = 'completado' AND fin IS NOT NULL"));
        Assert.Equal(1, await e.EnCentralAsync(
            $"SELECT COUNT(*) FROM syn_orden WHERE tipo = 'reanudarVenta' AND estado = 'pendiente' AND sucursal_id = {Bin(EscenarioDeSesion.SucursalId)} "
            + $"AND solicitada_por = {Bin(EscenarioCentral.AdministradorId)} AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.emergenciaId')) = '{abierta.Id}' AND JSON_EXTRACT(cuerpo, '$.epoca') = 1"));
        Assert.Equal(1, await CierresAsync(e));

        // AC-V2-37: repetir la vuelta no emite otra orden ni otra bitácora.
        Assert.Equal(VueltaDeConciliacionDeEmergencia.SinEmergencia, await ConciliarAsync(e));
        Assert.Equal((1, 1), (await ReanudarAsync(e), await CierresAsync(e)));

        // La sucursal reabre la venta y lo informa.
        await LatidoNuevoAsync(e);
        Assert.Equal(VueltaDeCambios.Aplicados, await OrdenesAsync(e));
        Assert.False(await SuspendidaAsync(e));
        Assert.Equal(1, await e.EnSucursalAsync($"SELECT COUNT(*) FROM syn_emergencia_local WHERE emergencia_id = {Bin(abierta.Id)} AND estado = 'aplicada'"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'reanudarVenta' AND estado = 'ejecutada'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT683_2_mutaciones_1_y_2_una_diferencia_detiene_el_paso_4_sin_cerrar_ni_reabrir_y_al_cuadrar_cierra()
    {
        var falso = new ParticipanteFalso();
        falso.Diferencias.Add(new DiferenciaDeConciliacion("prueba", "total_efectivo", "2417.63", "2400.00"));
        await using var e = await EnlazadaAsync(falso);
        var abierta = await ConciliandoAsync(e);
        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());
        Assert.Equal(VueltaDeCambios.Aplicados, await OrdenesAsync(e));
        Assert.Equal(VueltaDeConciliacionDeEmergencia.Esperando, await ConciliarAsync(e));
        await LatidoNuevoAsync(e);

        Assert.Equal(VueltaDeConciliacionDeEmergencia.Detenida, await ConciliarAsync(e));
        Assert.Equal(1, await PasoAsync(e, 4, "detenido"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_emergencia_paso WHERE paso = 5"));
        Assert.Equal(1, await e.EnCentralAsync(
            $"SELECT COUNT(*) FROM syn_emergencia WHERE id = {Bin(abierta.Id)} AND estado = 'conciliando' AND cerrada_en IS NULL AND resultado_verificacion LIKE '%total_efectivo%2417.63%'"));
        Assert.Equal(0, await ReanudarAsync(e));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'emergencia' AND accion = 'verificacion_con_diferencias'"));

        // Otra vuelta con la misma diferencia: sigue detenida, sin otra bitácora; la sucursal sigue sin vender.
        Assert.Equal(VueltaDeConciliacionDeEmergencia.Detenida, await ConciliarAsync(e));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'emergencia' AND accion = 'verificacion_con_diferencias'"));
        await LatidoNuevoAsync(e);
        Assert.Equal(VueltaDeCambios.AlDia, await OrdenesAsync(e));
        Assert.True(await SuspendidaAsync(e));

        // Cuadra: cierra sin repetir cerrar ni entregar.
        falso.Diferencias.Clear();
        Assert.Equal(VueltaDeConciliacionDeEmergencia.Cerrada, await ConciliarAsync(e));
        Assert.Equal((1, 1, 3), (falso.Cerrar, falso.Entregar, falso.Verificar));
        Assert.Equal(1, await ReanudarAsync(e));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT683_3_interrumpida_tras_el_paso_3_sigue_en_el_4_sin_repetir_los_anteriores()
    {
        var falso = new ParticipanteFalso { FallarAlVerificar = true };
        await using var e = await EnlazadaAsync(falso);
        _ = await ConciliandoAsync(e);
        Assert.Equal(VueltaDeConciliacionDeEmergencia.Esperando, await ConciliarAsync(e));
        await LatidoNuevoAsync(e);

        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => ConciliarAsync(e));
        Assert.Equal(1, await PasoAsync(e, 3, "completado"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_emergencia_paso WHERE paso = 4"));
        Assert.Equal(0, await ReanudarAsync(e));

        falso.FallarAlVerificar = false;
        Assert.Equal(VueltaDeConciliacionDeEmergencia.Cerrada, await ConciliarAsync(e));
        Assert.Equal((1, 1, 2), (falso.Cerrar, falso.Entregar, falso.Verificar));
        Assert.Equal(1, await ReanudarAsync(e));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT683_4_el_paso_2_espera_con_eventos_sin_enviar_y_con_operaciones_en_revision_y_lo_dice_en_el_detalle()
    {
        await using var e = await EnlazadaAsync();
        _ = await ConciliandoAsync(e);
        Assert.Equal(VueltaDeConciliacionDeEmergencia.Esperando, await ConciliarAsync(e));
        var desde = await e.EnSucursalAsync("SELECT COALESCE(MAX(ultima_secuencia), 0) FROM syn_bandeja_contador") + 1;
        await e.EventosAsync(desde, 4);

        await LatidoNuevoAsync(e);
        Assert.Equal(VueltaDeConciliacionDeEmergencia.Esperando, await ConciliarAsync(e));
        Assert.Contains("eventos sin enviar", await DetalleAsync(e, 2), StringComparison.Ordinal);

        // Enviados pero sin aplicar (sin aplicador: van a revisión, IT-419): aplicado_hasta no llega a secuencia_actual.
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            _ = await alcance.ServiceProvider.GetRequiredService<AplicarPendientes>().EjecutarAsync(EscenarioDeSesion.SucursalId, CancellationToken.None);
        }

        await LatidoNuevoAsync(e);
        Assert.Equal(VueltaDeConciliacionDeEmergencia.Esperando, await ConciliarAsync(e));
        Assert.Contains("operaciones en revision: 1", await DetalleAsync(e, 2), StringComparison.Ordinal);
        Assert.Equal(1, await PasoAsync(e, 2, "enCurso"));
        Assert.Equal(0, await ReanudarAsync(e));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT683_5_dos_vueltas_a_la_vez_dan_una_sola_transicion()
    {
        await using var e = await EnlazadaAsync();
        var abierta = await ConciliandoAsync(e);
        _ = await PasosHechosAsync(e, abierta.Id);

        var resultados = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => ConciliarAsync(e))));

        Assert.Single(resultados, r => r == VueltaDeConciliacionDeEmergencia.Cerrada);
        Assert.Equal((1, 1), (await ReanudarAsync(e), await CierresAsync(e)));
        Assert.Equal(1, await PasoAsync(e, 5, "completado"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT683_6_mutacion_6_con_el_candado_de_aplicacion_ocupado_no_avanza()
    {
        await using var e = await EnlazadaAsync();
        var abierta = await ConciliandoAsync(e);
        _ = await PasosHechosAsync(e, abierta.Id);

        await using var dueno = e.Central.Servicios.CreateAsyncScope();
        var dentro = await dueno.ServiceProvider.GetRequiredService<ICandadoPorClave>().EnExclusivaAsync(
            AplicarPendientes.Candado, EscenarioDeSesion.SucursalId.ToString(), _ => ConciliarAsync(e), VueltaDeConciliacionDeEmergencia.Cerrada, CancellationToken.None);

        Assert.Equal(VueltaDeConciliacionDeEmergencia.Ocupada, dentro);
        Assert.Equal(0, await ReanudarAsync(e));
        Assert.Equal(0, await PasoAsync(e, 5, "completado"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT683_7_mutacion_6_la_fila_bloqueada_se_lee_otra_vez_y_si_ya_no_esta_conciliando_no_hace_nada()
    {
        await using var e = await EnlazadaAsync();
        var abierta = await ConciliandoAsync(e);
        _ = await PasosHechosAsync(e, abierta.Id);

        // Otra transacción tiene la fila y la deja cerrada; la vuelta espera su bloqueo y ve el estado nuevo.
        await using var otra = new MySqlConnection(e.Central.Cadena);
        await otra.OpenAsync();
        await using var transaccion = await otra.BeginTransactionAsync();
        await using (var c = new MySqlCommand($"SELECT id FROM syn_emergencia WHERE id = {Bin(abierta.Id)} FOR UPDATE", otra, transaccion))
        {
            _ = await c.ExecuteScalarAsync();
        }

        await using (var c = new MySqlCommand($"UPDATE syn_emergencia SET estado = 'cerrada' WHERE id = {Bin(abierta.Id)}", otra, transaccion))
        {
            _ = await c.ExecuteNonQueryAsync();
        }

        var vuelta = Task.Run(() => ConciliarAsync(e));
        await Task.Delay(1500);
        Assert.False(vuelta.IsCompleted);
        await transaccion.CommitAsync();

        Assert.Equal(VueltaDeConciliacionDeEmergencia.SinEmergencia, await vuelta);
        Assert.Equal((0, 0), (await ReanudarAsync(e), await CierresAsync(e)));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT683_8_suspender_y_reanudar_en_el_mismo_latido_terminan_sin_suspender()
    {
        await using var e = await EnlazadaAsync();
        var abierta = await ConciliandoAsync(e);
        _ = await PasosHechosAsync(e, abierta.Id);
        Assert.Equal(VueltaDeConciliacionDeEmergencia.Cerrada, await ConciliarAsync(e));

        // Un solo latido entrega suspenderVenta (nunca entregada) y reanudarVenta.
        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());
        Assert.Equal(2, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_orden_recibida WHERE estado = 'pendiente'"));
        Assert.Equal(VueltaDeCambios.Aplicados, await OrdenesAsync(e));

        Assert.False(await SuspendidaAsync(e));
        Assert.Equal(1, await e.EnSucursalAsync($"SELECT COUNT(*) FROM syn_emergencia_local WHERE emergencia_id = {Bin(abierta.Id)} AND estado = 'aplicada'"));
        Assert.Equal(2, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_orden_recibida WHERE estado = 'ejecutada'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT683_9_mutacion_3_reanudar_venta_no_vence_ni_se_cancela_desde_el_portal()
    {
        await using var e = await EnlazadaAsync();
        var abierta = await ConciliandoAsync(e);
        _ = await PasosHechosAsync(e, abierta.Id);
        Assert.Equal(VueltaDeConciliacionDeEmergencia.Cerrada, await ConciliarAsync(e));
        var ordenId = Guid.Parse((string)(await e.Central.EscalarAsync("SELECT BIN_TO_UUID(id) FROM syn_orden WHERE tipo = 'reanudarVenta'"))!);

        // El portal no la cancela, ni antes de entregarse.
        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            var p = alcance.ServiceProvider;
            var cancelada = await new CancelarOrden(p.GetRequiredService<IConexionOperacion>(), p.GetRequiredService<IReloj>())
                .EjecutarAsync(EscenarioCentral.Sesion, EscenarioDeSesion.SucursalId, ordenId, CancellationToken.None);
            Assert.Equal("syn.orden.transicion_invalida", cancelada.Error?.Codigo);
        }

        // Más que la vigencia de 24 h en los dos relojes: el latido no la vence y la sucursal la ejecuta.
        e.Central.Reloj.Avanzar(TimeSpan.FromHours(30));
        e.Sucursal.Reloj.Avanzar(TimeSpan.FromHours(30));
        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(ordenId)} AND estado <> 'vencida'"));
        Assert.Equal(VueltaDeCambios.Aplicados, await OrdenesAsync(e));
        Assert.Equal(1, await e.EnSucursalAsync($"SELECT COUNT(*) FROM syn_orden_recibida WHERE id = {Bin(ordenId)} AND estado = 'ejecutada'"));
        Assert.False(await SuspendidaAsync(e));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(ordenId)} AND estado = 'ejecutada'"));
    }
}
