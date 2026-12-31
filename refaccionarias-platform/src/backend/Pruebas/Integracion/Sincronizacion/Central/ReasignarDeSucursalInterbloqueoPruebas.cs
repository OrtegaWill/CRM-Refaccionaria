using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-858 parte 2, ciclo 3 (SPEC-SYN-001 §6.6; hallazgo de IT-1189): orden de bloqueos estado de sucursal → PC → órdenes, forzado sin azar. Una conexión aparte
/// toma las filas como lo haría la otra transacción (la aplicación de un evento de la PC: estado y luego PC; la reasignación: PC y luego la orden) mientras la
/// operación corre. Con el orden viejo hay ciclo y MySQL revierte una (1213); con el nuevo, una espera a la otra. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class ReasignarDeSucursalInterbloqueoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Motivo = "Carrera forzada de la reasignacion (prueba ficticia)";
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;

    private static string Bin(object id) => $"UUID_TO_BIN('{id}')";

    /// <summary>S1 enlazada con una PC suspendida y con huella en la copia del central, S2 con enlace activo y S1 al corriente.</summary>
    private async Task<(SucursalEnlazada E, PcDePrueba Pc)> MontarAsync()
    {
        var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto, null, EscenarioCaja.Ajustes);
        var token = await e.Sucursal.AdministradorAsync();
        var pc = await e.Sucursal.NuevaPcActivaAsync(token, "equipo-858c");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(S1);
        _ = await e.Central.EjecutarSqlAsync(
            $"UPDATE syn_dispositivo SET huella = UNHEX('{Convert.ToHexString(RandomNumberGenerator.GetBytes(32))}'), estado = 'suspendida' WHERE id = {Bin(pc.Id)}");
        _ = await e.Central.EjecutarSqlAsync(
            "INSERT INTO syn_sucursal_enlace (id, organizacion_id, empresa_id, sucursal_id, estado, modo, clave_publica, huella_clave, creado_en, actualizado_en) VALUES "
            + $"({Bin(Guid.CreateVersion7())}, {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(S2)}, 'activo', 'nueva', 'clave-ficticia', "
            + $"UNHEX('{Convert.ToHexString(RandomNumberGenerator.GetBytes(32))}'), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        _ = await e.Central.EjecutarSqlAsync(
            "INSERT INTO syn_estado_sucursal (sucursal_id, empresa_id, pendientes, secuencia_actual, actualizado_en) "
            + $"VALUES ({Bin(S1)}, {Bin(EscenarioDeSesion.EmpresaId)}, 0, 0, UTC_TIMESTAMP(3)) ON DUPLICATE KEY UPDATE pendientes = 0, secuencia_actual = aplicado_hasta");
        _ = await e.Central.EjecutarSqlAsync("CREATE TABLE prueba_peso (n INT NOT NULL) ENGINE=InnoDB");
        return (e, pc);
    }

    private static async Task<Resultado<OrdenEmitidaDto>> ReasignarAsync(SucursalEnlazada e, Guid pc)
    {
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        var p = alcance.ServiceProvider;
        return await new ReasignarPcDeSucursal(
                p.GetRequiredService<IConexionOperacion>(), p.GetRequiredService<EmitirOrden>(), p.GetRequiredService<IReloj>(), p.GetRequiredService<NombresDePc>(),
                p.GetRequiredService<ILicencias>())
            .EjecutarAsync(EscenarioCentral.Sesion, S1, pc, S2, Motivo, null, CancellationToken.None);
    }

    private static async Task<RespuestaDeLineaBase> ResultadoAsync(SucursalEnlazada e, Guid orden)
    {
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        var identidad = new IdentidadDelEnlace(e.EnlaceId, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, S1, 1);
        return await alcance.ServiceProvider.GetRequiredService<RecibirResultadoDeOrden>().EjecutarAsync(
            identidad, orden, new ResultadoDeOrden(EstadosDeOrden.Ejecutada, "software"), CancellationToken.None);
    }

    private static async Task EjecutarAsync(MySqlConnection conexion, MySqlTransaction transaccion, string sql)
    {
        await using var comando = new MySqlCommand(sql, conexion, transaccion);
        _ = await comando.ExecuteNonQueryAsync();
    }

    /// <summary>Espera a que la operación quede detenida por un bloqueo, o a que termine sin detenerse (lo juzga la aserción de quien llama).</summary>
    private static async Task EsperarDetenidaAsync(SucursalEnlazada e, Task operacion)
    {
        var baseDeDatos = new MySqlConnectionStringBuilder(e.Central.Cadena).Database;
        for (var i = 0; i < 200 && !operacion.IsCompleted; i++)
        {
            var detenidas = Convert.ToInt64(
                await e.Central.EscalarAsync(
                    "SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id "
                    + $"WHERE t.trx_state = 'LOCK WAIT' AND p.db = '{baseDeDatos}'"),
                CultureInfo.InvariantCulture);
            if (detenidas >= 1)
            {
                return;
            }

            await Task.Delay(150);
        }

        Assert.True(operacion.IsCompleted, "La operación ni terminó ni quedó esperando un bloqueo.");
    }

    [Fact(Timeout = 240_000)]
    public async Task IT858_C3_1_con_un_evento_de_la_PC_aplicandose_la_reasignacion_toma_el_estado_antes_que_la_PC_y_no_se_interbloquea()
    {
        var (e, pc) = await MontarAsync();
        await using var _e = e;
        using var _pc = pc;

        // Lo que hace la aplicación de un evento de la PC: el estado de la sucursal (AplicacionEnElCentral) y después la PC (PcsEnElCentral).
        await using var aplicacion = new MySqlConnection(e.Central.Cadena);
        await aplicacion.OpenAsync();
        await using var transaccion = await aplicacion.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await EjecutarAsync(aplicacion, transaccion, $"SELECT epoca FROM syn_estado_sucursal WHERE sucursal_id = {Bin(S1)} FOR UPDATE");
        // Filas escritas para que, si hay ciclo, InnoDB revierta la reasignación (la más ligera) y no esta conexión.
        await EjecutarAsync(aplicacion, transaccion, "INSERT INTO prueba_peso (n) VALUES " + string.Join(",", Enumerable.Range(1, 200).Select(n => $"({n})")));

        var reasignacion = Task.Run(() => ReasignarAsync(e, pc.Id));
        await EsperarDetenidaAsync(e, reasignacion);

        var falloDeLaAplicacion = await Record.ExceptionAsync(async () =>
        {
            await EjecutarAsync(aplicacion, transaccion, $"SELECT version FROM syn_dispositivo WHERE id = {Bin(pc.Id)} FOR UPDATE");
            await transaccion.CommitAsync();
        });
        var falloDeLaReasignacion = await Record.ExceptionAsync(() => reasignacion);
        var resultado = falloDeLaReasignacion is null ? await reasignacion : null;
        Assert.True(
            falloDeLaAplicacion is null && falloDeLaReasignacion is null && resultado is { EsCorrecto: true },
            $"IT-1189 #1, interbloqueo. Aplicación: {falloDeLaAplicacion?.Message} | Reasignación: {falloDeLaReasignacion?.Message} {resultado?.Error?.Codigo}");
        Assert.Equal(1, Convert.ToInt64(
            await e.Central.EscalarAsync($"SELECT COUNT(*) FROM syn_orden WHERE tipo = 'moverPc' AND estado = 'pendiente' AND id = {Bin(resultado!.Valor.Id)}"),
            CultureInfo.InvariantCulture));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT858_C3_2_el_resultado_de_moverPc_toma_la_PC_antes_que_la_orden_y_no_se_interbloquea_con_quien_tiene_la_PC()
    {
        var (e, pc) = await MontarAsync();
        await using var _e = e;
        using var _pc = pc;
        var emitida = await ReasignarAsync(e, pc.Id);
        Assert.True(emitida.EsCorrecto, emitida.Error?.Codigo);

        // Lo que hace otra reasignación de la misma PC: la PC y después sus órdenes moverPc pendientes.
        await using var otra = new MySqlConnection(e.Central.Cadena);
        await otra.OpenAsync();
        await using var transaccion = await otra.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await EjecutarAsync(otra, transaccion, $"SELECT version FROM syn_dispositivo WHERE id = {Bin(pc.Id)} FOR UPDATE");
        await EjecutarAsync(otra, transaccion, "INSERT INTO prueba_peso (n) VALUES " + string.Join(",", Enumerable.Range(1, 200).Select(n => $"({n})")));

        var resultado = Task.Run(() => ResultadoAsync(e, emitida.Valor.Id));
        await EsperarDetenidaAsync(e, resultado);

        var falloDeLaOtra = await Record.ExceptionAsync(async () =>
        {
            await EjecutarAsync(otra, transaccion, $"SELECT estado FROM syn_orden WHERE id = {Bin(emitida.Valor.Id)} FOR UPDATE");
            await transaccion.CommitAsync();
        });
        var falloDelResultado = await Record.ExceptionAsync(() => resultado);
        var respuesta = falloDelResultado is null ? await resultado : null;
        Assert.True(
            falloDeLaOtra is null && falloDelResultado is null && respuesta is { Rechazo: null },
            $"IT-1189 #2, interbloqueo. Otra: {falloDeLaOtra?.Message} | Resultado: {falloDelResultado?.Message}");

        // El resultado se aplicó completo tras la espera: la orden ejecutada, la PC revocada en la copia y recibirPc al destino.
        Assert.Equal(1, Convert.ToInt64(
            await e.Central.EscalarAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(emitida.Valor.Id)} AND estado = 'ejecutada'"), CultureInfo.InvariantCulture));
        Assert.Equal(1, Convert.ToInt64(
            await e.Central.EscalarAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(pc.Id)} AND estado = 'revocada'"), CultureInfo.InvariantCulture));
        Assert.Equal(1, Convert.ToInt64(
            await e.Central.EscalarAsync($"SELECT COUNT(*) FROM syn_orden WHERE tipo = 'recibirPc' AND sucursal_id = {Bin(S2)} AND estado = 'pendiente'"),
            CultureInfo.InvariantCulture));
    }
}
