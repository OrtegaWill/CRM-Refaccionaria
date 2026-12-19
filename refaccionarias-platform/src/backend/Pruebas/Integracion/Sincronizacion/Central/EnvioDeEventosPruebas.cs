using System.Globalization;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>Una sucursal enlazada con el central simulado, con el envío automático apagado: la prueba da cada vuelta. Datos ficticios.</summary>
internal sealed class SucursalEnlazada : IAsyncDisposable
{
    private readonly string _archivo;

    private SucursalEnlazada(EscenarioCentral central, EscenarioDeSesion sucursal, Guid enlaceId, string archivo)
    {
        Central = central;
        Sucursal = sucursal;
        EnlaceId = enlaceId;
        _archivo = archivo;
    }

    public EscenarioCentral Central { get; }

    public EscenarioDeSesion Sucursal { get; }

    public Guid EnlaceId { get; }

    public RedSimulada Red => Central.Red;

    public static async Task<SucursalEnlazada> CrearAsync(MySqlDesechable mysql, string migraciones, IReadOnlyDictionary<string, string?>? central = null, IReadOnlyDictionary<string, string?>? sucursal = null,
        Action<IServiceCollection>? serviciosCentral = null, Action<IServiceCollection>? serviciosSucursal = null)
    {
        var c = await EscenarioCentral.CrearAsync(mysql, migraciones, ajustes: central, servicios: serviciosCentral);
        var archivo = Path.Combine(Path.GetTempPath(), "it411-" + Guid.NewGuid().ToString("N") + ".key");
        var ajustes = new Dictionary<string, string?>
        {
            ["Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace"] = archivo,
            ["Plataforma:Sincronizacion:Enlace:EnvioAutomatico"] = "false",
        };
        foreach (var (clave, valor) in sucursal ?? new Dictionary<string, string?>())
        {
            ajustes[clave] = valor;
        }

        var delEnlace = c.ServiciosDeSucursal();
        var s = await EscenarioCentral.ConSucursalLocalAsync(await EscenarioDeSesion.CrearAsync(mysql, migraciones, ajustes, servicios: x =>
        {
            delEnlace(x);
            serviciosSucursal?.Invoke(x);
        }));
        var codigo = await c.CodigoAsync(EscenarioDeSesion.SucursalId);
        await using var alcance = s.Servicios.CreateAsyncScope();
        var enlace = await alcance.ServiceProvider.GetRequiredService<EnlazarSucursal>().EjecutarAsync(EscenarioCentral.Url, codigo.Codigo, CancellationToken.None);
        Assert.True(enlace.EsCorrecto, enlace.Error?.Codigo);
        return new SucursalEnlazada(c, s, enlace.Valor.EnlaceId, archivo);
    }

    /// <summary>
    /// Eventos ficticios directo en la bandeja, en operaciones de <paramref name="porOperacion"/> eventos consecutivos. El contador avanza con ellos,
    /// como lo haría la bandeja: si no, el siguiente evento publicado repetiría secuencia.
    /// </summary>
    public Task EventosAsync(long desde, int cuantos, int porOperacion = 4) => Sucursal.EjecutarAsync(
        "SET SESSION cte_max_recursion_depth = 1000000; "
        + "INSERT INTO syn_bandeja_salida (id, empresa_id, sucursal_id, secuencia, operacion_id, tipo, version_tipo, cuerpo, ocurrio_en, estado, intentos, epoca) "
        + $"WITH RECURSIVE n(i) AS (SELECT {desde} UNION ALL SELECT i + 1 FROM n WHERE i < {desde + cuantos - 1}) "
        + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), i, "
        + $"UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-', LPAD(HEX(FLOOR((i - 1) / {porOperacion}) + 1), 12, '0'))), 'pruebab.evento.ficticio', 1, "
        + "JSON_OBJECT('n', i, 'importe', 2417.63), '2026-11-30 11:00:00.000', 'pendiente', 0, 1 FROM n; "
        + $"INSERT INTO syn_bandeja_contador (sucursal_id, ultima_secuencia) VALUES (UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), {desde + cuantos - 1}) AS n "
        + "ON DUPLICATE KEY UPDATE ultima_secuencia = GREATEST(syn_bandeja_contador.ultima_secuencia, n.ultima_secuencia)");

    public async Task<T> EnAlcanceAsync<T>(Func<IServiceProvider, Task<T>> trabajo)
    {
        await using var alcance = Sucursal.Servicios.CreateAsyncScope();
        return await trabajo(alcance.ServiceProvider);
    }

    public Task<VueltaDelEnlace> VueltaAsync() => EnAlcanceAsync(p => p.GetRequiredService<EnviarAlCentral>().EjecutarAsync(CancellationToken.None));

    public Task<VueltaDelEnlace> LatidoAsync() => EnAlcanceAsync(p => p.GetRequiredService<EnviarLatido>().EjecutarAsync(CancellationToken.None));

    public async Task<string> EstadoAsync() => (await EnAlcanceAsync(p => p.GetRequiredService<ConsultarEstadoDelEnlace>().EjecutarAsync(CancellationToken.None))).Central;

    public async Task<long> EnCentralAsync(string sql) => Convert.ToInt64(await Central.EscalarAsync(sql), CultureInfo.InvariantCulture);

    public Task<long> EnSucursalAsync(string sql) => Sucursal.ConsultarEscalarAsync<long>(sql);

    public async ValueTask DisposeAsync()
    {
        Sucursal.Dispose();
        await Central.DisposeAsync();
        File.Delete(_archivo);
    }
}

/// <summary>
/// IT-411 (SYN-02): envío de la bandeja de la sucursal al central y conducta ante cada respuesta de §7.1, latido, purga y <c>/syn/estado</c>.
/// Criterios 1, 2, 3, 5, 6, 7, 8 (dos tareas), 10, 11 y 13. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class EnvioDeEventosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string FilasDelCentral = "SELECT COUNT(*) FROM syn_bandeja_entrada";
    private const string RecibidoEnSucursal = "SELECT COALESCE(recibido_hasta, 0) FROM syn_enlace WHERE vigente = 1";

    private Task<SucursalEnlazada> EnlazadaAsync(IReadOnlyDictionary<string, string?>? central = null, IReadOnlyDictionary<string, string?>? sucursal = null) =>
        SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto, central, sucursal);

    [Fact(Timeout = 180_000)]
    public async Task IT411_1_1200_eventos_en_operaciones_de_4_llegan_en_lotes_de_a_lo_mas_el_tope_sin_partir_ninguna_operacion()
    {
        // Tope de 498 (no múltiplo de 4): con 500 el corte coincidiría con el fin de una operación y la regla no se pondría a prueba.
        await using var e = await EnlazadaAsync(sucursal: new Dictionary<string, string?> { ["Plataforma:Sincronizacion:Enlace:EventosPorLote"] = "498" });
        await e.EventosAsync(1, 1200);

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());

        var lotes = e.Red.Lotes.ToList();
        Assert.All(lotes, l => Assert.Equal(200, l.Estado));
        Assert.All(lotes, l => Assert.InRange(l.Eventos, 1, 498));
        Assert.Equal(1200, lotes.Sum(l => l.Eventos));
        for (var i = 1; i < lotes.Count; i++)
        {
            Assert.NotEqual(lotes[i - 1].Operaciones[^1], lotes[i].Operaciones[0]);
        }

        Assert.Equal(1200, await e.EnCentralAsync(FilasDelCentral));
        Assert.Equal(1200, await e.EnSucursalAsync(RecibidoEnSucursal));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE estado = 'pendiente'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT411_2_CP_SYN_61_respuesta_perdida_tras_guardar_el_reenvio_identico_responde_200_y_no_duplica()
    {
        await using var e = await EnlazadaAsync();
        await e.EventosAsync(1, 1200);
        e.Red.PerderRespuestasDeEventos = 1;

        Assert.Equal(VueltaDelEnlace.Falla, await e.VueltaAsync());
        Assert.Equal(500, await e.EnCentralAsync(FilasDelCentral));
        Assert.Equal(0, await e.EnSucursalAsync(RecibidoEnSucursal));
        e.Sucursal.Reloj.Avanzar(TimeSpan.FromMinutes(2));
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());

        var lotes = e.Red.Lotes.ToList();
        Assert.Equal((0, 500), (lotes[0].Estado, lotes[0].Eventos));
        Assert.Equal((200, 500), (lotes[1].Estado, lotes[1].Eventos));
        Assert.Equal(1200, await e.EnCentralAsync(FilasDelCentral));
        Assert.Equal(1200, await e.EnSucursalAsync(RecibidoEnSucursal));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT411_3_ante_un_hueco_la_sucursal_reenvia_desde_lo_que_el_central_tiene()
    {
        await using var e = await EnlazadaAsync();
        await e.EventosAsync(1, 5);
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        await e.EventosAsync(6, 5);
        await e.Sucursal.EjecutarAsync("UPDATE syn_enlace SET recibido_hasta = 6 WHERE vigente = 1");

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());

        Assert.Contains(e.Red.Lotes, l => l.Estado == 409);
        Assert.Equal(10, await e.EnCentralAsync(FilasDelCentral));
        Assert.Equal(10, await e.EnSucursalAsync(RecibidoEnSucursal));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT411_5_secuencia_usada_detiene_el_envio_y_la_vuelta_siguiente_no_llama_a_eventos()
    {
        await using var e = await EnlazadaAsync();
        await e.EventosAsync(1, 8);
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());

        // El mismo servidor copiado: las secuencias 5 a 8 renacen con otros eventos.
        await e.Sucursal.EjecutarAsync("UPDATE syn_bandeja_salida SET id = UUID_TO_BIN(UUID()), estado = 'pendiente' WHERE secuencia > 4");
        await e.Sucursal.EjecutarAsync("UPDATE syn_enlace SET recibido_hasta = 4 WHERE vigente = 1");
        Assert.Equal(VueltaDelEnlace.Detenida, await e.VueltaAsync());
        var llamadas = e.Red.LlamadasA("/eventos");

        Assert.Equal(VueltaDelEnlace.Detenida, await e.VueltaAsync());
        Assert.Equal(llamadas, e.Red.LlamadasA("/eventos"));
        Assert.Equal(409, e.Red.Lotes.Last().Estado);
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE envio_detenido = 'secuencia_usada'"));
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'envio_detenido_secuencia_usada'"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'alerta_secuencia'"));
        Assert.Equal(8, await e.EnCentralAsync(FilasDelCentral));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT411_6_enlace_suspendido_detiene_el_envio_y_la_sucursal_sigue_vendiendo()
    {
        await using var e = await EnlazadaAsync();
        await e.EventosAsync(1, 3);
        Assert.True((await e.Central.CambiarAsync("suspender", e.EnlaceId)).EsCorrecto);

        Assert.Equal(VueltaDelEnlace.Suspendida, await e.VueltaAsync());
        Assert.Equal("suspendido", await e.EstadoAsync());
        Assert.Equal(VueltaDelEnlace.Suspendida, await e.VueltaAsync());
        Assert.Equal(0, e.Red.LlamadasA("/eventos"));

        // Una venta (un evento en su operación) se confirma igual: la venta no espera a la red (§4 punto 2).
        var venta = await e.EnAlcanceAsync(async p =>
        {
            var operacion = p.GetRequiredService<IConexionOperacion>();
            var eventos = p.GetRequiredService<IEventos>();
            return await operacion.EjecutarAsync(
                async ct =>
                {
                    _ = await eventos.PublicarAsync(
                        new EventoNuevo(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, "pruebab.venta.confirmada", 1, "{\"importe\":2417.63}", e.Sucursal.Reloj.Ahora), ct);
                    return Resultado.Correcto();
                },
                CancellationToken.None);
        });
        Assert.True(venta.EsCorrecto);
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = 'pruebab.venta.confirmada' AND estado = 'pendiente'"));

        // Reactivado, el latido lo devuelve a enlazado y el envío sigue.
        Assert.True((await e.Central.CambiarAsync("reactivar", e.EnlaceId)).EsCorrecto);
        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        Assert.Equal(4, await e.EnCentralAsync(FilasDelCentral));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT411_7_413_parte_el_lote_a_la_mitad_y_termina_de_enviar()
    {
        // El central acepta a lo más 64 KB; la sucursal arma lotes de hasta 1 MB, así que 500 eventos no caben y 124 sí. La mitad se ajusta al fin
        // de operación anterior (operaciones de 4): 250 → 248 y 125 → 124, porque nunca se parte una operación.
        await using var e = await EnlazadaAsync(central: new Dictionary<string, string?> { ["Plataforma:Sincronizacion:Enlace:BytesPorLote"] = "65536" });
        await e.EventosAsync(1, 1000);

        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());

        var lotes = e.Red.Lotes.ToList();
        Assert.Equal(new[] { 413, 413, 200 }, lotes.Take(3).Select(l => l.Estado));
        Assert.Equal(new[] { 500, 248, 124 }, lotes.Take(3).Select(l => l.Eventos));
        Assert.Equal(1000, await e.EnCentralAsync(FilasDelCentral));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT411_7_503_con_retry_after_no_vuelve_a_llamar_antes_de_ese_tiempo()
    {
        await using var e = await EnlazadaAsync();
        await e.EventosAsync(1, 4);
        var ocupado = 1;
        e.Red.Interceptar = _ =>
        {
            if (Interlocked.Exchange(ref ocupado, 0) == 0)
            {
                return null;
            }

            var r = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
            return r;
        };

        Assert.Equal(VueltaDelEnlace.Falla, await e.VueltaAsync());
        e.Sucursal.Reloj.Avanzar(TimeSpan.FromSeconds(29));
        Assert.Equal(VueltaDelEnlace.EnEspera, await e.VueltaAsync());
        Assert.Equal(1, e.Red.LlamadasA("/eventos"));
        e.Sucursal.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        Assert.Equal(2, e.Red.LlamadasA("/eventos"));
        Assert.Equal(4, await e.EnCentralAsync(FilasDelCentral));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT411_8_dos_tareas_de_envio_en_el_mismo_servidor_solo_una_llama()
    {
        await using var e = await EnlazadaAsync();
        await e.EventosAsync(1, 6);
        var puerta = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        e.Red.Retraso = puerta;

        // Barrera: la primera vuelta queda detenida en la red con el candado tomado; la segunda corre completa mientras tanto.
        var primera = e.VueltaAsync();
        await e.Red.EnLaPuerta.Task.WaitAsync(TimeSpan.FromSeconds(20));
        var segunda = await e.VueltaAsync();
        puerta.SetResult();

        Assert.Equal(VueltaDelEnlace.Ocupada, segunda);
        Assert.Equal(VueltaDelEnlace.Enviada, await primera);
        Assert.Equal(1, e.Red.LlamadasA("/desafios"));
        Assert.Equal(1, e.Red.LlamadasA("/eventos"));
        Assert.Equal(6, await e.EnCentralAsync(FilasDelCentral));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT411_10_CP_SYN_73_la_purga_no_borra_lo_pendiente_ni_lo_enviado_por_encima_de_purgable_hasta()
    {
        await using var e = await EnlazadaAsync();
        await e.EventosAsync(1, 10);
        await e.Sucursal.EjecutarAsync("UPDATE syn_bandeja_salida SET estado = 'enviado', enviado_en = '2026-08-01 00:00:00.000' WHERE secuencia <= 6");
        await e.Sucursal.EjecutarAsync("UPDATE syn_enlace SET purgable_hasta = 3 WHERE vigente = 1");
        e.Sucursal.Reloj.Avanzar(TimeSpan.FromDays(200));

        var purgados = await e.EnAlcanceAsync(p => p.GetRequiredService<PurgarBandejaDeSalida>().EjecutarAsync(CancellationToken.None));

        Assert.Equal(3, purgados);
        Assert.Equal(4, await e.EnSucursalAsync("SELECT MIN(secuencia) FROM syn_bandeja_salida"));
        Assert.Equal(4, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE estado = 'pendiente'"));
        Assert.Equal(3, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_bandeja_salida WHERE estado = 'enviado'"));
    }

    [Theory(Timeout = 120_000)]
    [InlineData(121, 1)]
    [InlineData(119, 0)]
    [InlineData(-121, 1)]
    public async Task IT411_11_latido_con_el_reloj_desfasado_marca_y_deja_bitacora_en_los_dos_lados(int segundos, int marca)
    {
        await using var e = await EnlazadaAsync();
        e.Sucursal.Reloj.Avanzar(TimeSpan.FromSeconds(segundos));

        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());

        Assert.Equal(marca, await e.EnCentralAsync("SELECT marca_desfase FROM syn_estado_sucursal"));
        Assert.Equal(segundos, await e.EnCentralAsync("SELECT desfase_segundos FROM syn_estado_sucursal"));
        Assert.Equal(marca, await e.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'desfase_reloj'"));
        Assert.Equal(marca, await e.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'desfase_reloj'"));
        Assert.Equal(marca, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE desfase_segundos IS NOT NULL"));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT411_13_estado_del_central_en_la_sucursal()
    {
        await using var e = await EnlazadaAsync();
        Assert.Equal("enlazado", await e.EstadoAsync());

        e.Red.Cortada = true;
        Assert.Equal(VueltaDelEnlace.Falla, await e.LatidoAsync());
        Assert.Equal("sin-conexion", await e.EstadoAsync());
        e.Red.Cortada = false;
        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());
        Assert.Equal("enlazado", await e.EstadoAsync());

        Assert.True((await e.Central.CambiarAsync("revocar", e.EnlaceId)).EsCorrecto);
        Assert.Equal(VueltaDelEnlace.Suspendida, await e.LatidoAsync());
        Assert.Equal("revocado", await e.EstadoAsync());
    }

    [Fact(Timeout = 120_000)]
    public async Task IT411_13_sin_enlace_el_estado_es_no_configurado()
    {
        using var s = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var alcance = s.Servicios.CreateAsyncScope();
        Assert.Equal("no-configurado", (await alcance.ServiceProvider.GetRequiredService<ConsultarEstadoDelEnlace>().EjecutarAsync(CancellationToken.None)).Central);
        Assert.Equal(VueltaDelEnlace.SinEnlace, await alcance.ServiceProvider.GetRequiredService<EnviarAlCentral>().EjecutarAsync(CancellationToken.None));
    }
}
