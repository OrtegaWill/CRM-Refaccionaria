using MySqlConnector;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 8 (IT-1129): la toma de la cola se repite cuando MySQL la elige víctima de un interbloqueo (1213) con el descarte. El cruce se arma sin azar:
/// una conexión aparte retiene el comprobante (como el descarte) y pesa más que la toma; la toma retiene la entrada y espera el comprobante en la llave foránea de la bitácora;
/// al pedir la aparte la entrada se cierra el ciclo y la víctima es la toma.
/// </summary>
public sealed class TomarConInterbloqueoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 180_000)]
    public async Task Punto8_la_toma_victima_de_un_interbloqueo_se_repite_y_envia_una_sola_vez()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await m.ComprobanteAsync();
        await using var aparte = await ArmarCruceAsync(m, id);

        // La víctima fue la toma: la aparte ya tiene la entrada y el reintento espera detrás de ella.
        var vuelta = await IniciarAsync(m, aparte);
        await EsperarBloqueadasAsync(m, 1);
        await aparte.Transaccion.CommitAsync();

        Assert.Equal(VueltaDeCola.Siguiente, await vuelta);
        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Single(m.Espia.Enviadas);
        Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"comprobante_id = UUID_TO_BIN('{id}') AND operacion = 'enviar' AND resultado = 'enviando'"));
        Assert.Equal(1, await m.E.ConsultarEscalarAsync<int>($"SELECT intentos FROM fis_cola WHERE comprobante_id = UUID_TO_BIN('{id}')"));
    }

    [Fact(Timeout = 180_000)]
    public async Task Punto8_si_el_descarte_gana_durante_el_reintento_no_se_envia_nada()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await m.ComprobanteAsync();
        await using var aparte = await ArmarCruceAsync(m, id);

        var vuelta = await IniciarAsync(m, aparte);
        await EsperarBloqueadasAsync(m, 1);
        var donde = $"comprobante_id = UUID_TO_BIN('{id}')";
        await aparte.EjecutarAsync($"UPDATE fis_comprobante SET estado = 'descartado', version = version + 1 WHERE id = UUID_TO_BIN('{id}')");
        await aparte.EjecutarAsync($"UPDATE fis_cola SET estado = 'terminada', ultima_falla = 'descartado', version = version + 1 WHERE {donde}");
        await aparte.EjecutarAsync($"UPDATE fis_comprobante_documento SET activo = 0, version = version + 1 WHERE {donde}");
        await aparte.Transaccion.CommitAsync();

        var fallo = await Record.ExceptionAsync(() => vuelta);
        Assert.Null(fallo);
        Assert.Empty(m.Espia.Enviadas);
        Assert.Equal("descartado", await m.EstadoAsync(id));
        Assert.Equal("terminada", await m.ColaAsync(id));
        Assert.Equal(0, await m.E.ContarAsync("fis_bitacora", $"{donde} AND operacion = 'enviar'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task Punto8_agotados_los_tres_intentos_el_error_sube_y_la_entrada_sigue_pendiente()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await m.ComprobanteAsync();
        await m.E.EjecutarAsync("CREATE TABLE prueba_intentos (n INT AUTO_INCREMENT PRIMARY KEY) ENGINE=MyISAM");
        await m.E.EjecutarAsync(
            "CREATE TRIGGER prueba_choque_fis BEFORE INSERT ON fis_bitacora FOR EACH ROW BEGIN IF NEW.operacion = 'enviar' THEN INSERT INTO prueba_intentos VALUES (NULL); "
            + "SIGNAL SQLSTATE '40001' SET MYSQL_ERRNO = 1213, MESSAGE_TEXT = 'bloqueo mutuo inyectado'; END IF; END");

        var fallo = await Record.ExceptionAsync(m.VueltaAsync);

        Assert.Equal(1213, Assert.IsType<MySqlException>(fallo).Number);
        Assert.Equal(3, await m.E.ConsultarEscalarAsync<int>("SELECT COUNT(*) FROM prueba_intentos"));
        Assert.Equal("pendiente", await m.ColaAsync(id));
        Assert.Equal(0, await m.E.ConsultarEscalarAsync<int>($"SELECT intentos FROM fis_cola WHERE comprobante_id = UUID_TO_BIN('{id}')"));
        Assert.Empty(m.Espia.Enviadas);
    }

    /// <summary>La conexión aparte con el comprobante retenido y filas de más: pesa más que la toma, así que la víctima será la toma.</summary>
    private static async Task<Aparte> ArmarCruceAsync(MundoDeTimbrado m, Guid id)
    {
        await m.E.EjecutarAsync("CREATE TABLE prueba_peso (id INT AUTO_INCREMENT PRIMARY KEY, x CHAR(20) NOT NULL) ENGINE=InnoDB");
        var a = new Aparte(new MySqlConnection(m.E.Cadena));
        await a.Conexion.OpenAsync();
        a.Transaccion = await a.Conexion.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        for (var i = 0; i < 20; i++)
        {
            await a.EjecutarAsync("INSERT INTO prueba_peso (x) VALUES " + string.Join(",", Enumerable.Repeat("('peso')", 50)));
        }

        _ = await a.EscalarAsync($"SELECT id FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}') FOR UPDATE");
        return a;
    }

    /// <summary>Lanza la vuelta, espera a que la toma esté esperando el comprobante y cierra el ciclo pidiendo la entrada.</summary>
    private static async Task<Task<VueltaDeCola>> IniciarAsync(MundoDeTimbrado m, Aparte a)
    {
        var vuelta = Task.Run(m.VueltaAsync);
        await EsperarBloqueadasAsync(m, 1);
        _ = await a.EscalarAsync("SELECT id FROM fis_cola FOR UPDATE");
        return vuelta;
    }

    private sealed class Aparte(MySqlConnection conexion) : IAsyncDisposable
    {
        public MySqlConnection Conexion { get; } = conexion;

        public MySqlTransaction Transaccion { get; set; } = null!;

        public async Task EjecutarAsync(string sql)
        {
            await using var c = new MySqlCommand(sql, Conexion, Transaccion);
            _ = await c.ExecuteNonQueryAsync();
        }

        public async Task<object?> EscalarAsync(string sql)
        {
            await using var c = new MySqlCommand(sql, Conexion, Transaccion);
            return await c.ExecuteScalarAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await Conexion.DisposeAsync();
        }
    }

    private static async Task EsperarBloqueadasAsync(MundoDeTimbrado m, int esperas)
    {
        var e = m.E;
        var baseDeDatos = await e.ConsultarEscalarAsync<string>("SELECT DATABASE()");
        for (var i = 0; i < 200; i++)
        {
            var n = await e.ConsultarEscalarAsync<long>(
                "SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id "
                + $"WHERE t.trx_state = 'LOCK WAIT' AND p.db = '{baseDeDatos}' AND p.id <> CONNECTION_ID()");
            if (n >= esperas)
            {
                return;
            }

            await Task.Delay(150);
        }

        Assert.Fail($"No llegaron a esperar {esperas} transacciones.");
    }
}
