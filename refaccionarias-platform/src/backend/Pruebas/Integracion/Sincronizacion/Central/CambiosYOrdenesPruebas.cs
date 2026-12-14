using System.Collections.Concurrent;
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

/// <summary>Lo que controla el aplicador de cambios de prueba: lo aplicado, en orden, y el cursor en que falla.</summary>
public sealed class EstadoDeCambiosDePrueba
{
    public ConcurrentQueue<SobreDeCambio> Aplicados { get; } = new();

    public long? FallarEnCursor { get; set; }
}

/// <summary>
/// Aplicador de cambios solo de pruebas (IT-584): escribe en <c>prueba_cambio</c> por la conexión de la operación (la transacción que abre SYN) y, si
/// el cursor es el de falla, devuelve <c>Error</c> DESPUÉS de escribir, para que la prueba vea que se revierte. Idempotente por id. Datos ficticios.
/// </summary>
internal sealed class AplicadorDeCambioDePrueba(EstadoDeCambiosDePrueba estado, IConexionOperacion operacion) : IAplicadorDeCambio
{
    public const string Tabla = "CREATE TABLE prueba_cambio (id BINARY(16) PRIMARY KEY, cursor_cambio BIGINT NOT NULL)";

    public IReadOnlyList<string> Tipos => ["prueba.registro.actualizado"];

    public IReadOnlyList<int> Versiones => [1];

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeCambio cambio, CancellationToken cancelacion)
    {
        _ = await new ComandosSql(operacion).EjecutarAsync(
            "INSERT INTO prueba_cambio (id, cursor_cambio) VALUES (@id, @c) ON DUPLICATE KEY UPDATE cursor_cambio = @c", cancelacion, ("@id", cambio.Id), ("@c", cambio.Cursor));
        if (estado.FallarEnCursor == cambio.Cursor)
        {
            return ResultadoDeAplicacion.Error("prueba.falla");
        }

        estado.Aplicados.Enqueue(cambio);
        return ResultadoDeAplicacion.Aplicado;
    }
}

/// <summary>Una orden fuera de la lista cerrada que alguien implementó (mutación 1 de IT-584): nunca debe ejecutarse.</summary>
internal sealed class OrdenFueraDeListaDePrueba(ConcurrentQueue<Guid> ejecutadas) : IOrdenDelCentral
{
    public string Tipo => "ejecutarSql";

    public Task<ResultadoDeOrden> EjecutarAsync(OrdenDelCentral orden, CancellationToken cancelacion)
    {
        ejecutadas.Enqueue(orden.Id);
        return Task.FromResult(new ResultadoDeOrden("ejecutada", null));
    }
}

/// <summary>
/// IT-584 (SYN-06): flujo de cambios hacia la sucursal y órdenes del central (SPEC-SYN-002 §7.1, §7.2, §8.8 y §10; SPEC-SYN-003 CP-SYN-87). Central y
/// sucursal en dos bases; la otra sucursal se enlaza solo en el central (token propio). Literales propios (L4); datos ficticios.
/// </summary>
public sealed class CambiosYOrdenesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string TipoDePrueba = "prueba.registro.actualizado";

    private sealed record Pareja(SucursalEnlazada E, EstadoDeCambiosDePrueba Estado, ConcurrentQueue<Guid> FueraDeLista) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => E.DisposeAsync();
    }

    private async Task<Pareja> CrearAsync()
    {
        var estado = new EstadoDeCambiosDePrueba();
        var fuera = new ConcurrentQueue<Guid>();
        var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto, serviciosSucursal: s =>
        {
            s.AddScoped<IAplicadorDeCambio>(p => new AplicadorDeCambioDePrueba(estado, p.GetRequiredService<IConexionOperacion>()));
            s.AddScoped<IOrdenDelCentral>(_ => new OrdenFueraDeListaDePrueba(fuera));
        });
        await e.Sucursal.EjecutarAsync(AplicadorDeCambioDePrueba.Tabla);
        return new Pareja(e, estado, fuera);
    }

    private static async Task<long> RegistrarAsync(Pareja p, Guid sucursalId, string tipo = TipoDePrueba, string datos = "{\"nombre\":\"Registro ficticio\",\"limite\":2417.63}")
    {
        await using var alcance = p.E.Central.Servicios.CreateAsyncScope();
        var operacion = alcance.ServiceProvider.GetRequiredService<IConexionOperacion>();
        var registro = alcance.ServiceProvider.GetRequiredService<IRegistroDeCambios>();
        return (await operacion.EjecutarAsync(async ct => Resultado.Correcto(await registro.RegistrarAsync(EscenarioDeSesion.EmpresaId, sucursalId, tipo, 1, datos, ct)), CancellationToken.None)).Valor;
    }

    private static async Task<Resultado<OrdenEmitidaDto>> EmitirAsync(Pareja p, Guid sucursalId, string tipo, Guid dispositivoId)
    {
        await using var alcance = p.E.Central.Servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<EmitirOrden>().EjecutarAsync(EscenarioCentral.Sesion, sucursalId, tipo, dispositivoId, CancellationToken.None);
    }

    private static Task<VueltaDeCambios> BajarAsync(Pareja p) => p.E.EnAlcanceAsync(s => s.GetRequiredService<BajarCambios>().EjecutarAsync(CancellationToken.None));

    private static Task<VueltaDeCambios> OrdenesAsync(Pareja p) => p.E.EnAlcanceAsync(s => s.GetRequiredService<EjecutarOrdenesDelCentral>().EjecutarAsync(CancellationToken.None));

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    [Fact(Timeout = 180_000)]
    public async Task IT584_1_SPEC_SYN_002_8_8_la_sucursal_baja_y_aplica_sus_cambios_en_orden_por_cursor_una_sola_vez()
    {
        await using var p = await CrearAsync();
        using var otra = (await p.E.Central.EnlaceConTokenAsync(EscenarioDeSesion.OtraSucursalId)).Servidor;
        var cursores = new List<long>();
        for (var i = 0; i < 3; i++)
        {
            cursores.Add(await RegistrarAsync(p, EscenarioDeSesion.SucursalId));
        }

        Assert.Equal(1, await RegistrarAsync(p, EscenarioDeSesion.OtraSucursalId));
        Assert.Equal([1L, 2L, 3L], cursores);
        Assert.Equal(VueltaDeCambios.AlDia, await BajarAsync(p)); // sin latido que avise, no se llama al central

        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT hay_cambios FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(VueltaDeCambios.Aplicados, await BajarAsync(p));

        var aplicados = p.Estado.Aplicados.ToList();
        Assert.Equal([1L, 2L, 3L], aplicados.Select(a => a.Cursor));
        Assert.All(aplicados, a => Assert.Equal((EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId), (a.EmpresaId, a.SucursalId)));
        Assert.Contains("2417.63", aplicados[0].Datos, StringComparison.Ordinal);
        Assert.Equal(3, await p.E.EnSucursalAsync("SELECT cursor_cambios FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(3, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM prueba_cambio"));

        // El siguiente latido aún avisa (el central no sabe que se aplicó el 3); la descarga desde 3 no trae nada y confirma; el que sigue ya no avisa.
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        Assert.Equal(VueltaDeCambios.AlDia, await BajarAsync(p));
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        Assert.Equal(0, await p.E.EnSucursalAsync("SELECT hay_cambios FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(3, p.Estado.Aplicados.Count);
        Assert.Equal(3, await p.E.EnCentralAsync($"SELECT cambios_confirmados_hasta FROM syn_estado_sucursal WHERE sucursal_id = {Bin(EscenarioDeSesion.SucursalId)}"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT584_2_D2_el_cursor_no_avanza_sobre_un_cambio_no_aplicado_ni_sin_aplicador_y_el_error_queda_visible()
    {
        await using var p = await CrearAsync();
        for (var i = 0; i < 3; i++)
        {
            _ = await RegistrarAsync(p, EscenarioDeSesion.SucursalId);
        }

        p.Estado.FallarEnCursor = 2;
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());

        Assert.Equal(VueltaDeCambios.Detenida, await BajarAsync(p));
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT cursor_cambios FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM prueba_cambio")); // lo que escribió el cambio 2 se revirtió
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND cambios_detenidos LIKE 'error:prueba.falla%cursor 2'"));
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace' AND accion = 'cambios_detenidos'"));

        // Otra vuelta con la misma falla: no avanza ni repite la bitácora.
        Assert.Equal(VueltaDeCambios.Detenida, await BajarAsync(p));
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT cursor_cambios FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace' AND accion = 'cambios_detenidos'"));

        // Corregido el aplicador, sigue donde iba. Un tipo sin aplicador detiene igual y no se salta.
        p.Estado.FallarEnCursor = null;
        Assert.Equal(VueltaDeCambios.Aplicados, await BajarAsync(p));
        Assert.Equal(3, await p.E.EnSucursalAsync("SELECT cursor_cambios FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(0, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND cambios_detenidos IS NOT NULL"));

        _ = await RegistrarAsync(p, EscenarioDeSesion.SucursalId, "prueba.otro.tipo");
        _ = await RegistrarAsync(p, EscenarioDeSesion.SucursalId);
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        Assert.Equal(VueltaDeCambios.Detenida, await BajarAsync(p));
        Assert.Equal(3, await p.E.EnSucursalAsync("SELECT cursor_cambios FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND cambios_detenidos LIKE 'sin_aplicador prueba.otro.tipo%'"));
        Assert.Equal([1L, 2L, 3L], p.Estado.Aplicados.Select(a => a.Cursor));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT584_3_una_sucursal_no_recibe_cambios_ni_ordenes_de_otra_ni_contesta_por_ella()
    {
        await using var p = await CrearAsync();
        var (_, tokenOtra, servidor) = await p.E.Central.EnlaceConTokenAsync(EscenarioDeSesion.OtraSucursalId);
        using var _servidor = servidor;
        _ = await RegistrarAsync(p, EscenarioDeSesion.SucursalId);
        _ = await RegistrarAsync(p, EscenarioDeSesion.OtraSucursalId, datos: "{\"de\":\"otra\"}");
        var deLaOtra = await EmitirAsync(p, EscenarioDeSesion.OtraSucursalId, "suspenderPc", Guid.Parse("00000000-0000-7000-8000-0000000c5840"));
        Assert.True(deLaOtra.EsCorrecto, deLaOtra.Error?.Codigo);

        // La otra sucursal, con su token, solo ve su cambio.
        var cambios = await p.E.Central.ConTokenAsync(HttpMethod.Get, "cambios?desde=0&limite=50", tokenOtra, "{}");
        Assert.Equal(HttpStatusCode.OK, cambios.Estado);
        var lista = cambios.Cuerpo.GetProperty("cambios").EnumerateArray().ToList();
        Assert.Single(lista);
        Assert.Equal(EscenarioDeSesion.OtraSucursalId, lista[0].GetProperty("sucursalId").GetGuid());
        Assert.Equal("otra", lista[0].GetProperty("datos").GetProperty("de").GetString());

        // Esta sucursal: su latido no trae la orden de la otra, solo aplica su cambio, y no puede contestar la orden ajena (404, sigue pendiente).
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        Assert.Equal(0, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_orden_recibida"));
        Assert.Equal(VueltaDeCambios.Aplicados, await BajarAsync(p));
        Assert.Equal([EscenarioDeSesion.SucursalId], p.Estado.Aplicados.Select(a => a.SucursalId));

        // Aunque la orden ajena llegara a esta sucursal, el central no la acepta de ella (404 y sigue pendiente; la sucursal no reintenta para siempre).
        await p.E.Sucursal.EjecutarAsync(
            "INSERT INTO syn_orden_recibida (id, empresa_id, sucursal_id, tipo, cuerpo, vence_en, estado, recibida_en) VALUES "
            + $"({Bin(deLaOtra.Valor.Id)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(EscenarioDeSesion.SucursalId)}, 'suspenderPc', JSON_OBJECT('dispositivoId', '00000000-0000-7000-8000-0000000c5840'), "
            + "'2026-12-30 00:00:00.000', 'pendiente', '2026-11-30 12:00:00.000')");
        Assert.Equal(VueltaDeCambios.Aplicados, await OrdenesAsync(p));
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT informada FROM syn_orden_recibida"));
        Assert.Equal(1, await p.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(deLaOtra.Valor.Id)} AND estado = 'pendiente'"));
        Assert.Equal(0, await p.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden' AND accion = 'resultado'"));

        // Y la otra sí la recibe en su latido.
        var latido = await p.E.Central.ConTokenAsync(
            "latido", tokenOtra, "{\"epoca\":1,\"version\":\"1.0.0\",\"secuenciaActual\":0,\"pendientes\":0,\"versiones\":[],\"reloj\":\"2026-11-30T12:00:00Z\"}");
        Assert.Equal(HttpStatusCode.OK, latido.Estado);
        Assert.Equal(deLaOtra.Valor.Id, latido.Cuerpo.GetProperty("ordenes")[0].GetProperty("id").GetGuid());
        Assert.True(latido.Cuerpo.GetProperty("hayCambios").GetBoolean());
    }

    [Fact(Timeout = 180_000)]
    public async Task IT584_4_CP_SYN_87_PC_suspendida_desde_el_portal_la_siguiente_peticion_se_rechaza_y_queda_en_las_dos_bitacoras()
    {
        await using var p = await CrearAsync();
        var (acceso, _, pc) = await p.E.Sucursal.AdministradorDesdeUnaPcAsync();
        using var _pc = pc;
        var ruta = EscenarioSincronizacion.RutaDe(pc.Id.ToString());
        Assert.Equal(HttpStatusCode.OK, (await p.E.Sucursal.ConPcAsync(HttpMethod.Get, ruta, acceso, pc)).Estado);

        var orden = await EmitirAsync(p, EscenarioDeSesion.SucursalId, "suspenderPc", pc.Id);
        Assert.True(orden.EsCorrecto, orden.Error?.Codigo);
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        Assert.Equal(VueltaDeCambios.Aplicados, await OrdenesAsync(p));

        var despues = await p.E.Sucursal.ConPcAsync(HttpMethod.Get, ruta, acceso, pc);
        Assert.Equal(HttpStatusCode.Forbidden, despues.Estado);
        Assert.Equal(1, await p.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(pc.Id)} AND estado = 'suspendida'"));

        // Bitácora de la sucursal: la orden con quién la pidió, y el cambio de la PC. Bitácora del central: emitir (con el usuario del portal) y resultado.
        Assert.Equal(1, await p.E.EnSucursalAsync(
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden_central' AND accion = 'ejecutada' AND entidad_id = {Bin(orden.Valor.Id)} "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.solicitadaPor')) = '{EscenarioCentral.AdministradorId}'"));
        Assert.Equal(1, await p.E.EnSucursalAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'pc' AND accion = 'suspender' AND entidad_id = {Bin(pc.Id)}"));
        Assert.Equal(1, await p.E.EnCentralAsync(
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden' AND accion = 'emitir' AND entidad_id = {Bin(orden.Valor.Id)} AND usuario_id = {Bin(EscenarioCentral.AdministradorId)}"));
        Assert.Equal(1, await p.E.EnCentralAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden' AND accion = 'resultado' AND entidad_id = {Bin(orden.Valor.Id)}"));
        Assert.Equal(1, await p.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(orden.Valor.Id)} AND estado = 'ejecutada'"));

        // Repetir latido y vuelta no ejecuta otra vez: el central ya no la manda y la sucursal ya la informó.
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        Assert.Equal(VueltaDeCambios.AlDia, await OrdenesAsync(p));
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden_central'"));

        // Revocar por orden también: la PC suspendida queda revocada.
        var revocar = await EmitirAsync(p, EscenarioDeSesion.SucursalId, "revocarPc", pc.Id);
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        Assert.Equal(VueltaDeCambios.Aplicados, await OrdenesAsync(p));
        Assert.Equal(1, await p.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(pc.Id)} AND estado = 'revocada'"));
        Assert.Equal(1, await p.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(revocar.Valor.Id)} AND estado = 'ejecutada'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT584_5_SPEC_SYN_002_10_una_orden_fuera_de_la_lista_cerrada_no_se_emite_ni_se_ejecuta_aunque_alguien_la_implemente()
    {
        await using var p = await CrearAsync();
        var emitida = await EmitirAsync(p, EscenarioDeSesion.SucursalId, "ejecutarSql", Guid.Parse("00000000-0000-7000-8000-0000000c5841"));
        Assert.False(emitida.EsCorrecto);
        Assert.Equal("syn.orden.no_permitida", emitida.Error!.Codigo);
        Assert.Equal(0, await p.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden"));

        // Aunque llegue (fila escrita a mano en el central), la sucursal la rechaza sin ejecutarla.
        var id = Guid.Parse("00000000-0000-7000-8000-0000000c5842");
        _ = await p.E.Central.EjecutarSqlAsync(
            "INSERT INTO syn_orden (id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, creado_en) VALUES "
            + $"({Bin(id)}, {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(EscenarioDeSesion.SucursalId)}, 'ejecutarSql', JSON_OBJECT('sql', 'DROP TABLE x'), "
            + $"{Bin(EscenarioCentral.AdministradorId)}, '2026-12-30 00:00:00.000', 'pendiente', '2026-11-30 12:00:00.000')");
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        Assert.Equal(VueltaDeCambios.Aplicados, await OrdenesAsync(p));

        Assert.Empty(p.FueraDeLista);
        Assert.Equal(1, await p.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_orden_recibida WHERE id = {Bin(id)} AND estado = 'rechazada' AND detalle = 'fuera_de_lista' AND informada = 1"));
        Assert.Equal(1, await p.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(id)} AND estado = 'rechazada' AND detalle = 'fuera_de_lista'"));
        Assert.Equal(1, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden_central' AND accion = 'rechazada'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT584_6_D3_la_orden_vencida_no_se_ejecuta_ni_en_la_sucursal_ni_se_manda_desde_el_central()
    {
        await using var p = await CrearAsync();
        var token = await p.E.Sucursal.AdministradorAsync();
        using var pc = await p.E.Sucursal.NuevaPcActivaAsync(token, "Caja vencida");

        // La sucursal recibe la orden pero su reloj ya pasó la vigencia (24 h por omisión): no la ejecuta y la informa vencida.
        var orden = await EmitirAsync(p, EscenarioDeSesion.SucursalId, "revocarPc", pc.Id);
        Assert.Equal(p.E.Central.Reloj.Ahora.AddHours(24), orden.Valor.VenceEn);
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        p.E.Sucursal.Reloj.Avanzar(TimeSpan.FromHours(25));
        Assert.Equal(VueltaDeCambios.Aplicados, await OrdenesAsync(p));
        Assert.Equal(1, await p.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(pc.Id)} AND estado = 'activa'"));
        Assert.Equal(1, await p.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_orden_recibida WHERE id = {Bin(orden.Valor.Id)} AND estado = 'vencida'"));
        Assert.Equal(1, await p.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(orden.Valor.Id)} AND estado = 'vencida'"));

        // En el central, una orden vencida no viaja en el latido y queda vencida.
        var otra = await EmitirAsync(p, EscenarioDeSesion.SucursalId, "suspenderPc", pc.Id);
        p.E.Central.Reloj.Avanzar(TimeSpan.FromHours(25));
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        Assert.Equal(0, await p.E.EnSucursalAsync($"SELECT COUNT(*) FROM syn_orden_recibida WHERE id = {Bin(otra.Valor.Id)}"));
        Assert.Equal(1, await p.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(otra.Valor.Id)} AND estado = 'vencida'"));
    }
}
