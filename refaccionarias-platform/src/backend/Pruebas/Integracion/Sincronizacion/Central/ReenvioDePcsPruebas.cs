using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Api;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-647 (SPEC-SYN-002 §8.6; ADR-016): una sucursal ya enlazada reenvía UNA vez sus PCs no pendientes al central, con su versión actual, solo cuando el
/// central ya tiene un envío o la línea base aceptada. Central y sucursal en dos bases. Literales propios (L4); nombres ficticios.
/// </summary>
public sealed class ReenvioDePcsPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Tipo = "syn.pc.actualizada";

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static Task<VueltaDeReenvio> ReenviarAsync(SucursalEnlazada e) =>
        e.EnAlcanceAsync(p => p.GetRequiredService<ReenviarPcs>().EjecutarAsync(CancellationToken.None));

    private static Task<long> EventosDeAsync(SucursalEnlazada e, Guid pcId) =>
        e.EnSucursalAsync($"SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = '{Tipo}' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.id')) = '{pcId}'");

    /// <summary>Una PC de otra sucursal escrita a mano en la base de la sucursal: no debe viajar nunca.</summary>
    private static Task AjenaAsync(SucursalEnlazada e, Guid id) => e.Sucursal.EjecutarAsync(
        "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, activada_en, creado_en, version) "
        + $"VALUES ({Bin(id)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(EscenarioDeSesion.OtraSucursalId)}, 'caja-ajena-647', 'caja', 'activa', 'clave-ficticia', "
        + "UTC_TIMESTAMP(3), UTC_TIMESTAMP(3), 3)");

    [Fact(Timeout = 300_000)]
    public async Task IT647_1_una_sucursal_ya_enlazada_reenvia_una_vez_sus_pcs_no_pendientes_con_su_version_y_llegan_al_central()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await e.Sucursal.AdministradorAsync();
        using var activa = await e.Sucursal.NuevaPcActivaAsync(token, "caja-reenvio-1");
        using var suspendida = await e.Sucursal.NuevaPcActivaAsync(token, "caja-reenvio-2");
        Assert.Equal(HttpStatusCode.OK, (await e.Sucursal.EnviarAsync(
            HttpMethod.Post, $"/api/v1/syn/dispositivos/{suspendida.Id}/suspender", token, new { }, EscenarioDeSesion.LaDeDesarrollo)).Estado);
        var pendiente = await e.Sucursal.RegistrarAsync(token, "caja-reenvio-pendiente");
        var pendienteId = Guid.Parse(pendiente.Propiedad("id")!);
        var ajenaId = Guid.Parse("00000000-0000-7000-8000-000000647001");
        await AjenaAsync(e, ajenaId);
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);

        // Como una sucursal enlazada antes de IT-609: el central no tiene sus PCs.
        _ = await e.Central.EjecutarSqlAsync("DELETE FROM syn_dispositivo");
        var versionSuspendida = await e.EnSucursalAsync($"SELECT version FROM syn_dispositivo WHERE id = {Bin(suspendida.Id)}");
        var antes = await e.EnSucursalAsync($"SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = '{Tipo}'");

        // IT-692: registrar ya publica la PC pendiente; el reenvío no debe agregarle otro evento.
        var deLaPendienteAntes = await EventosDeAsync(e, pendienteId);

        Assert.Equal(VueltaDeReenvio.Reenviadas, await ReenviarAsync(e));

        // Un evento por PC no pendiente de la sucursal; ni la pendiente ni la de otra sucursal; la versión de la PC no sube.
        Assert.Equal(antes + 2, await e.EnSucursalAsync($"SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = '{Tipo}'"));
        Assert.Equal(deLaPendienteAntes, await EventosDeAsync(e, pendienteId));
        Assert.Equal(0, await EventosDeAsync(e, ajenaId));
        Assert.Equal(versionSuspendida, await e.EnSucursalAsync($"SELECT version FROM syn_dispositivo WHERE id = {Bin(suspendida.Id)}"));
        Assert.Equal(1, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND pcs_reenviadas_en IS NOT NULL"));
        Assert.Equal(1, await e.EnSucursalAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace' AND accion = '{ReenviarPcs.AccionDeBitacora}'"));

        // Tras la vuelta, las dos llegan al central con su estado y su versión, y solo ellas.
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(activa.Id)} AND estado = 'activa' AND clave_publica IS NOT NULL"));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(suspendida.Id)} AND estado = 'suspendida' AND version = {versionSuspendida}"));
        Assert.Equal(2, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_dispositivo"));

        // Una segunda vuelta no vuelve a publicar.
        var despues = await e.EnSucursalAsync($"SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = '{Tipo}'");
        Assert.Equal(VueltaDeReenvio.YaReenviadas, await ReenviarAsync(e));
        Assert.Equal(despues, await e.EnSucursalAsync($"SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo = '{Tipo}'"));
        Assert.Equal(1, await e.EnSucursalAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'enlace' AND accion = '{ReenviarPcs.AccionDeBitacora}'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT647_2_no_reenvia_antes_de_que_el_central_tenga_algun_envio_o_la_linea_base_aceptada()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await e.Sucursal.AdministradorAsync();
        using var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-reenvio-3");
        var antes = await EventosDeAsync(e, pc.Id);

        // Sin envíos (recibido_hasta nulo) ni línea base aceptada: un envío anularía la línea base.
        Assert.Equal(VueltaDeReenvio.Pendiente, await ReenviarAsync(e));
        await e.Sucursal.EjecutarAsync(
            "INSERT INTO syn_linea_base (id, organizacion_id, empresa_id, sucursal_id, epoca, corte, partes, totales, estado, creado_en, actualizado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(EscenarioDeSesion.SucursalId)}, 1, 0, 0, "
            + "JSON_ARRAY(), 'rechazada', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        Assert.Equal(VueltaDeReenvio.Pendiente, await ReenviarAsync(e));
        Assert.Equal(antes, await EventosDeAsync(e, pc.Id));
        Assert.Equal(0, await e.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE pcs_reenviadas_en IS NOT NULL"));

        // Una línea base aceptada de OTRA época (tras nueva-epoca, recibido_hasta = 0) no cuenta: la de la época nueva aún no llega.
        await e.Sucursal.EjecutarAsync("UPDATE syn_linea_base SET estado = 'aceptada'");
        await e.Sucursal.EjecutarAsync("UPDATE syn_enlace SET epoca = 2, recibido_hasta = 0");
        Assert.Equal(VueltaDeReenvio.Pendiente, await ReenviarAsync(e));
        Assert.Equal(antes, await EventosDeAsync(e, pc.Id));

        // Con la línea base aceptada de la época del enlace (corte 0, sin envíos) sí.
        await e.Sucursal.EjecutarAsync("UPDATE syn_linea_base SET epoca = 2");
        Assert.Equal(VueltaDeReenvio.Reenviadas, await ReenviarAsync(e));
        Assert.Equal(antes + 1, await EventosDeAsync(e, pc.Id));
    }

    [Fact(Timeout = 60_000)]
    public async Task IT647_4_una_falla_del_reenvio_se_registra_y_no_detiene_la_vuelta_de_la_tarea()
    {
        // Sin ReenviarPcs registrado, resolverlo lanza: el paso de la tarea lo atrapa, lo registra y devuelve nulo en lugar de propagar.
        await using var servicios = new ServiceCollection().BuildServiceProvider();
        var registro = new RegistroDePrueba();
        Assert.Null(await ReenvioDePcsEnLaTarea.IntentarAsync(servicios, registro, CancellationToken.None));
        Assert.Equal(1, registro.Avisos);
    }

    private sealed class RegistroDePrueba : ILogger
    {
        public int Avisos { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning && exception is not null)
            {
                Avisos++;
            }
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT647_3_con_el_enlace_suspendido_no_reenvia()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await e.Sucursal.AdministradorAsync();
        using var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-reenvio-4");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        await e.Sucursal.EjecutarAsync("UPDATE syn_enlace SET estado = 'suspendido'");
        var antes = await EventosDeAsync(e, pc.Id);
        Assert.Equal(VueltaDeReenvio.SinEnlace, await ReenviarAsync(e));
        Assert.Equal(antes, await EventosDeAsync(e, pc.Id));
    }
}
