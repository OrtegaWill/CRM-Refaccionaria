using System.Data;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-1172 (IT-597; SPEC-SYN-005 §6 paso 1; SPEC-SYN-001 §8.9): el orden de bloqueos de la apertura de emergencia, forzado sin azar. Una conexión aparte
/// toma las filas como el latido (estado, luego enlace en modo compartido) mientras la apertura corre. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class EmergenciaInterbloqueoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    /// <summary>Sucursal enlazada con <c>syn.emergencia.minutos_sin_latido</c> = 30 en el central (dato ficticio de prueba).</summary>
    private async Task<SucursalEnlazada> EnlazadaAsync()
    {
        var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        _ = await e.Central.EjecutarSqlAsync(
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), id, 'sucursal', {Bin(EscenarioDeSesion.SucursalId)}, '30', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'syn.emergencia.minutos_sin_latido'");
        return e;
    }

    private static async Task<Resultado<EmergenciaDto>> AbrirAsync(SucursalEnlazada e)
    {
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<AbrirEmergencia>().EjecutarAsync(
            EscenarioCentral.Sesion, EscenarioDeSesion.SucursalId, "Carrera forzada (prueba ficticia)", CancellationToken.None);
    }

    private static string Hora(SucursalEnlazada e) => e.Central.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

    private static async Task EjecutarAsync(MySqlConnection conexion, MySqlTransaction transaccion, string sql)
    {
        await using var comando = new MySqlCommand(sql, conexion, transaccion);
        _ = await comando.ExecuteNonQueryAsync();
    }

    /// <summary>Espera a que la apertura quede detenida por un bloqueo, o a que termine sin detenerse (lo juzga la aserción de quien llama).</summary>
    private static async Task EsperarDetenidaAsync(SucursalEnlazada e, Task apertura)
    {
        var baseDeDatos = new MySqlConnectionStringBuilder(e.Central.Cadena).Database;
        for (var i = 0; i < 200 && !apertura.IsCompleted; i++)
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

        Assert.True(apertura.IsCompleted, "La apertura ni terminó ni quedó esperando un bloqueo.");
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1172_1_IT597_con_el_latido_a_medias_la_apertura_espera_sin_interbloqueo_y_ve_el_latido_confirmado()
    {
        await using var e = await EnlazadaAsync();
        Assert.Equal(VueltaDelEnlace.Enviada, await e.LatidoAsync());
        e.Central.Reloj.Avanzar(TimeSpan.FromMinutes(31));
        _ = await e.Central.EjecutarSqlAsync("CREATE TABLE prueba_peso (n INT NOT NULL) ENGINE=InnoDB");

        await using var latido = new MySqlConnection(e.Central.Cadena);
        await latido.OpenAsync();
        await using var transaccion = await latido.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await EjecutarAsync(latido, transaccion, $"SELECT epoca FROM syn_estado_sucursal WHERE sucursal_id = {Bin(EscenarioDeSesion.SucursalId)} FOR UPDATE");
        // Filas escritas para que, si hay ciclo, InnoDB revierta la apertura (la más ligera) y no esta conexión.
        await EjecutarAsync(latido, transaccion, "INSERT INTO prueba_peso (n) VALUES " + string.Join(",", Enumerable.Range(1, 200).Select(n => $"({n})")));

        var apertura = Task.Run(() => AbrirAsync(e));
        await EsperarDetenidaAsync(e, apertura);

        // Lo que hace el latido después: el enlace en modo compartido, su hora y la confirmación.
        var falloDelLatido = await Record.ExceptionAsync(async () =>
        {
            await EjecutarAsync(latido, transaccion, $"SELECT epoca FROM syn_sucursal_enlace WHERE sucursal_vigente = {Bin(EscenarioDeSesion.SucursalId)} FOR SHARE");
            await EjecutarAsync(
                latido, transaccion,
                $"UPDATE syn_estado_sucursal SET ultimo_latido_en = '{Hora(e)}' "
                + $"WHERE sucursal_id = {Bin(EscenarioDeSesion.SucursalId)}");
            await transaccion.CommitAsync();
        });
        var falloDeLaApertura = await Record.ExceptionAsync(() => apertura);
        Assert.True(falloDelLatido is null && falloDeLaApertura is null, $"Interbloqueo. Latido: {falloDelLatido?.Message} | Apertura: {falloDeLaApertura?.Message}");

        Assert.Equal("syn.emergencia.sucursal_en_linea", (await apertura).Error?.Codigo);
        Assert.Equal(0, Convert.ToInt64(await e.Central.EscalarAsync("SELECT COUNT(*) FROM syn_emergencia"), CultureInfo.InvariantCulture));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1172_2_IT597_la_apertura_espera_al_cambio_del_enlace_y_no_abre_sobre_uno_revocado()
    {
        await using var e = await EnlazadaAsync();

        await using var revocacion = new MySqlConnection(e.Central.Cadena);
        await revocacion.OpenAsync();
        await using var transaccion = await revocacion.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await EjecutarAsync(revocacion, transaccion, $"UPDATE syn_sucursal_enlace SET estado = 'revocado' WHERE sucursal_vigente = {Bin(EscenarioDeSesion.SucursalId)}");

        var apertura = Task.Run(() => AbrirAsync(e));
        await EsperarDetenidaAsync(e, apertura);
        await transaccion.CommitAsync();

        Assert.Equal("core.no_existe", (await apertura).Error?.Codigo);
        Assert.Equal(0, Convert.ToInt64(await e.Central.EscalarAsync("SELECT COUNT(*) FROM syn_emergencia"), CultureInfo.InvariantCulture));
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1172_3_IT597_un_primer_latido_confirmado_mientras_la_apertura_espera_el_enlace_tambien_cuenta()
    {
        await using var e = await EnlazadaAsync();
        _ = await e.Central.EjecutarSqlAsync($"DELETE FROM syn_estado_sucursal WHERE sucursal_id = {Bin(EscenarioDeSesion.SucursalId)}");

        await using var latido = new MySqlConnection(e.Central.Cadena);
        await latido.OpenAsync();
        await using var transaccion = await latido.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await EjecutarAsync(latido, transaccion, $"SELECT epoca FROM syn_sucursal_enlace WHERE sucursal_vigente = {Bin(EscenarioDeSesion.SucursalId)} FOR SHARE");

        var apertura = Task.Run(() => AbrirAsync(e));
        await EsperarDetenidaAsync(e, apertura);
        await EjecutarAsync(
            latido, transaccion,
            "INSERT INTO syn_estado_sucursal (sucursal_id, empresa_id, epoca, ultimo_latido_en, actualizado_en) "
            + $"VALUES ({Bin(EscenarioDeSesion.SucursalId)}, {Bin(EscenarioDeSesion.EmpresaId)}, 1, '{Hora(e)}', '{Hora(e)}')");
        await transaccion.CommitAsync();

        Assert.Equal("syn.emergencia.sucursal_en_linea", (await apertura).Error?.Codigo);
    }
}
