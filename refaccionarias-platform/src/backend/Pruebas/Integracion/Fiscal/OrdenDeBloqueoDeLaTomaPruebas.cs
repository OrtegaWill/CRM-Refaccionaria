using System.Diagnostics.Metrics;
using System.Net;
using MySqlConnector;
using Plataforma.Compartido.Datos;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Transversales;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// IT-1208 (SPEC-FIS-001 §6.1 punto 8; DEC-310, DEC-295: sin cambio de restauración ni fusión y sin PAC productivo): la toma de la cola, de timbrado y de cancelación, bloquea primero el comprobante
/// y después su entrada, el mismo orden que anotar, descartar, verificar y cancelar. Sin azar: una conexión aparte retiene el comprobante (como el descarte) y se observa desde otra conexión que la
/// toma espera SIN haber tomado la entrada; con el ciclo cerrado (la aparte pide además la entrada) no hay interbloqueo ni repetición. Va en la colección sin paralelismo porque el contador de
/// repeticiones es del proceso entero y <c>TomarConInterbloqueoPruebas</c> provoca repeticiones de la misma operación. Literales propios (L4); datos ficticios.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class OrdenDeBloqueoDeLaTomaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 240_000)]
    public async Task IT1208_la_toma_de_timbrado_espera_el_comprobante_sin_haber_tomado_la_entrada()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await m.ComprobanteAsync();
        await using var aparte = await RetenerComprobanteAsync(m, id);

        var vuelta = Task.Run(m.VueltaAsync);
        await EsperarBloqueadasAsync(m, 1);

        // Mientras dura la retención: la entrada está LIBRE (la toma no la ha bloqueado; un UPDATE sin confirmar no se ve desde otra conexión, el candado sí), sigue pendiente, sin intento
        // y sin renglón «enviar» en la bitácora.
        Assert.True(await EntradaLibreAsync(m, $"comprobante_id = UUID_TO_BIN('{id}')"), "la toma bloqueó la entrada antes que el comprobante");
        Assert.Equal("pendiente", await m.ColaAsync(id));
        Assert.Equal(0, await m.E.ConsultarEscalarAsync<int>($"SELECT intentos FROM fis_cola WHERE comprobante_id = UUID_TO_BIN('{id}')"));
        Assert.Equal(0, await m.E.ContarAsync("fis_bitacora", $"comprobante_id = UUID_TO_BIN('{id}') AND operacion = 'enviar'"));
        Assert.Empty(m.Espia.Enviadas);

        await aparte.Transaccion.CommitAsync();

        Assert.Equal(VueltaDeCola.Siguiente, await vuelta);
        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Single(m.Espia.Enviadas);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1208_la_toma_de_cancelacion_espera_el_comprobante_sin_haber_tomado_la_entrada()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await CancelacionPendienteAsync(m);
        await using var aparte = await RetenerComprobanteAsync(m, id);

        var vuelta = Task.Run(m.VueltaAsync);
        await EsperarBloqueadasAsync(m, 1);

        var donde = $"comprobante_id = UUID_TO_BIN('{id}') AND operacion = 'cancelar'";
        Assert.True(await EntradaLibreAsync(m, donde), "la toma de cancelación bloqueó la entrada antes que el comprobante");
        Assert.Equal("pendiente", await m.E.ConsultarEscalarAsync<string>($"SELECT estado FROM fis_cola WHERE {donde}"));
        Assert.Equal(0, await m.E.ConsultarEscalarAsync<int>($"SELECT intentos FROM fis_cola WHERE {donde}"));
        Assert.Equal(0, await m.E.ContarAsync("fis_bitacora", $"{donde} AND resultado = 'enviando'"));
        Assert.Empty(m.Espia.Cancelaciones);

        await aparte.Transaccion.CommitAsync();

        Assert.Equal(VueltaDeCola.Siguiente, await vuelta);
        Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"{donde} AND resultado = 'enviando'"));
        Assert.Equal(1, await m.E.ConsultarEscalarAsync<int>($"SELECT intentos FROM fis_cola WHERE {donde}"));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT1208_con_el_ciclo_cerrado_la_toma_no_es_victima_ni_se_repite()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await m.ComprobanteAsync();
        using var cuenta = new CuentaDeReintentos("fis.cola.tomar");
        await using var aparte = await RetenerComprobanteAsync(m, id);

        var vuelta = Task.Run(m.VueltaAsync);
        await EsperarBloqueadasAsync(m, 1);
        // La aparte pide ahora la entrada: con el orden viejo cerraba el ciclo y MySQL elegía a la toma (1213); con el nuevo la entrada está libre.
        _ = await aparte.EscalarAsync("SELECT id FROM fis_cola FOR UPDATE");
        // Por condición, no por tiempo: la toma sigue esperando el comprobante (en LOCK WAIT) después de que la aparte pidió la entrada.
        await EsperarBloqueadasAsync(m, 1);
        Assert.False(vuelta.IsCompleted);
        await aparte.Transaccion.CommitAsync();

        Assert.Equal(VueltaDeCola.Siguiente, await vuelta);
        Assert.Equal(0, cuenta.Total);
        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"comprobante_id = UUID_TO_BIN('{id}') AND operacion = 'enviar' AND resultado = 'enviando'"));
        Assert.Equal(1, await m.E.ConsultarEscalarAsync<int>($"SELECT intentos FROM fis_cola WHERE comprobante_id = UUID_TO_BIN('{id}')"));
        Assert.Single(m.Espia.Enviadas);
    }

    /// <summary>
    /// Si la entrada de la cola está libre: una conexión nueva la pide con <c>FOR UPDATE NOWAIT</c> y la suelta al instante. Si otra transacción la tiene bloqueada, MySQL responde 3572 y no espera.
    /// </summary>
    private static async Task<bool> EntradaLibreAsync(MundoDeTimbrado m, string donde)
    {
        await using var conexion = new MySqlConnection(m.E.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        try
        {
            await using var comando = new MySqlCommand($"SELECT id FROM fis_cola WHERE {donde} FOR UPDATE NOWAIT", conexion, transaccion);
            Assert.NotNull(await comando.ExecuteScalarAsync());
            return true;
        }
        catch (MySqlException ex) when (ex.Number == 3572)
        {
            return false;
        }
    }

    /// <summary>Un comprobante ya timbrado con su cancelación pedida y vencida en la cola, sin atender todavía.</summary>
    private static async Task<Guid> CancelacionPendienteAsync(MundoDeTimbrado m)
    {
        var e = m.E;
        var cancela = await EscenarioFiscal.UsuarioAsync(e, "cancela", "fis.factura.cancelar", "fis.comprobante.consultar");
        var id = await m.ComprobanteAsync();
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal("timbrado", await m.EstadoAsync(id));
        var version = await e.ConsultarEscalarAsync<int>($"SELECT version FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')");
        var r = await e.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/fis/comprobantes/{id}/cancelar", cancela,
            new { cancelacionId = Guid.CreateVersion7(), motivo = "02", observaciones = "Cancelada en la prueba", autorizacionId = (Guid?)null, version }, Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        await e.EjecutarAsync("UPDATE fis_cola SET proximo_en = '2000-01-01' WHERE operacion = 'cancelar' AND estado = 'pendiente'");
        Assert.Equal(1, await e.ContarAsync("fis_cola", $"comprobante_id = UUID_TO_BIN('{id}') AND operacion = 'cancelar' AND estado = 'pendiente'"));
        return id;
    }

    /// <summary>La conexión aparte con el comprobante retenido (lo que hace el descarte).</summary>
    private static async Task<Aparte> RetenerComprobanteAsync(MundoDeTimbrado m, Guid id)
    {
        var a = new Aparte(new MySqlConnection(m.E.Cadena));
        await a.Conexion.OpenAsync();
        a.Transaccion = await a.Conexion.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        _ = await a.EscalarAsync($"SELECT id FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}') FOR UPDATE");
        return a;
    }

    private sealed class Aparte(MySqlConnection conexion) : IAsyncDisposable
    {
        public MySqlConnection Conexion { get; } = conexion;

        public MySqlTransaction Transaccion { get; set; } = null!;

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

    /// <summary>Cuenta las repeticiones que el medidor de la plataforma publica para una operación.</summary>
    private sealed class CuentaDeReintentos : IDisposable
    {
        private readonly MeterListener _escucha = new();
        private long _total;

        public CuentaDeReintentos(string operacion)
        {
            _escucha.InstrumentPublished = (instrumento, escucha) =>
            {
                if (instrumento.Meter.Name == ReintentoDeOperacion.NombreDelMedidor && instrumento.Name == ReintentoDeOperacion.ContadorDeReintentos)
                {
                    escucha.EnableMeasurementEvents(instrumento);
                }
            };
            _escucha.SetMeasurementEventCallback<long>((_, medida, etiquetas, _) =>
            {
                foreach (var etiqueta in etiquetas)
                {
                    if (etiqueta.Key == "operacion" && etiqueta.Value is string nombre && nombre == operacion)
                    {
                        _ = Interlocked.Add(ref _total, medida);
                    }
                }
            });
            _escucha.Start();
        }

        public long Total => Interlocked.Read(ref _total);

        public void Dispose() => _escucha.Dispose();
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
