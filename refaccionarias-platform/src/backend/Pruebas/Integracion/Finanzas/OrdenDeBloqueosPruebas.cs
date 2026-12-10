using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// SPEC-FIN-001 §5.1, orden de bloqueos (IT-043 ciclo 1): en todo FIN el orden es línea (o candado) del cliente, documentos por identificador y saldos a favor por identificador. Las
/// pruebas arman el cruce que antes se interbloqueaba reteniendo una fila con una conexión aparte, sin depender de la suerte ni del reintento (FIN no reintenta: un 1213 sube como excepción).
/// </summary>
public sealed class OrdenDeBloqueosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static Task<Plataforma.Compartido.Resultado<SaldoFavorRegistrado>> Registrar(EscenarioDeSesion e, string token, string cliente, decimal importe) =>
        e.ComoAsync(token, s => s.GetRequiredService<ISaldosFavor>().RegistrarAsync(Guid.Parse(cliente), new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), importe, null, CancellationToken.None));

    private static Task<Plataforma.Compartido.Resultado<SaldoFavorAplicado>> Aplicar(EscenarioDeSesion e, string token, string cliente, OrigenDeOperacion destino, decimal importe) =>
        e.ComoAsync(token, s => s.GetRequiredService<ISaldosFavor>().AplicarAsync(Guid.Parse(cliente), destino, importe, CancellationToken.None));

    /// <summary>
    /// Una fecha de creación relativa al reloj del escenario, que es el que usa el producto al registrar (L25). Con el reloj real, el saldo «antiguo»
    /// dejaba de serlo en cuanto la fecha real pasaba de la fija del escenario más los días restados, y la prueba fallaba sola desde cierta fecha (IT-512).
    /// </summary>
    private static string CreadoHaceDias(EscenarioDeSesion e, int dias) =>
        "'" + e.Reloj.Ahora.UtcDateTime.AddDays(-dias).ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + "'";

    /// <summary>El orden de los identificadores en la base: byte a byte, de izquierda a derecha.</summary>
    private static int PorBytes(Guid a, Guid b) => a.ToByteArray(bigEndian: true).AsSpan().SequenceCompareTo(b.ToByteArray(bigEndian: true));

    /// <summary>Una conexión aparte con una transacción que retiene la fila de un saldo a favor hasta que se suelta.</summary>
    private sealed class Retencion : IAsyncDisposable
    {
        private readonly MySqlConnection _conexion;
        private MySqlTransaction? _transaccion;

        private Retencion(MySqlConnection conexion, MySqlTransaction transaccion)
        {
            _conexion = conexion;
            _transaccion = transaccion;
        }

        public static async Task<Retencion> TomarAsync(EscenarioDeSesion e, Guid saldo)
        {
            var conexion = new MySqlConnection(e.Cadena);
            await conexion.OpenAsync();
            var transaccion = await conexion.BeginTransactionAsync();
            await using var orden = new MySqlCommand($"SELECT saldo FROM fin_saldo_favor WHERE id = UUID_TO_BIN('{saldo}') FOR UPDATE", conexion, transaccion);
            _ = await orden.ExecuteScalarAsync();
            return new Retencion(conexion, transaccion);
        }

        public async Task SoltarAsync()
        {
            if (_transaccion is not null)
            {
                await _transaccion.CommitAsync();
                await _transaccion.DisposeAsync();
                _transaccion = null;
            }
        }

        public async ValueTask DisposeAsync()
        {
            await SoltarAsync();
            await _conexion.DisposeAsync();
        }
    }

    /// <summary>Espera, con tope, a que haya al menos <paramref name="esperas"/> transacciones de esta base esperando un bloqueo.</summary>
    private static async Task EsperarBloqueadasAsync(EscenarioDeSesion e, int esperas)
    {
        var baseDeDatos = await e.ConsultarEscalarAsync<string>("SELECT DATABASE()");
        for (var i = 0; i < 300; i++)
        {
            var n = await e.ConsultarEscalarAsync<long>(
                "SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id "
                + $"WHERE t.trx_state = 'LOCK WAIT' AND p.db = '{baseDeDatos}'");
            if (n >= esperas)
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"No llegaron a esperar {esperas} transacciones.");
    }

    /// <summary>Intenta tomar la fila sin esperar: true si alguien más la tiene bloqueada (error 3572 de MySQL).</summary>
    private static async Task<bool> EstaBloqueadaAsync(EscenarioDeSesion e, Guid saldo)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        try
        {
            await using var orden = new MySqlCommand($"SELECT saldo FROM fin_saldo_favor WHERE id = UUID_TO_BIN('{saldo}') FOR UPDATE NOWAIT", conexion, transaccion);
            _ = await orden.ExecuteScalarAsync();
            return false;
        }
        catch (MySqlException ex) when (ex.Number == 3572)
        {
            return true;
        }
    }

    [Theory(Timeout = 120_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BR_FIN_004_aplicar_y_revertir_una_aplicacion_con_dos_saldos_en_orden_cruzado_no_se_interbloquean_y_toman_los_saldos_por_identificador(bool conLinea)
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var cliente = await e.ClienteAsync(admin, "Cliente de saldos cruzados");
        if (conLinea)
        {
            _ = await e.LineaOkAsync(admin, cliente, 10_000m, 30);
        }

        // B (reciente, 10) se registra primero y A (antiguo, 50) después: por identificador B va antes que A; por fecha, A antes que B.
        var b = (await Registrar(e, admin, cliente, 10m)).Valor.SaldoFavorId;
        var a = (await Registrar(e, admin, cliente, 50m)).Valor.SaldoFavorId;
        Assert.True(PorBytes(b, a) < 0, "La prueba necesita que B tenga el identificador menor.");
        await e.EjecutarAsync($"UPDATE fin_saldo_favor SET creado_en = {CreadoHaceDias(e, 10)} WHERE id = UUID_TO_BIN('{a}')");

        // D1 usa A y B (30 de A; después 25 más: 20 de A y 5 de B) y se revierte D0, de modo que A (30) y B (5) quedan con saldo y D1 toca los dos.
        var d0 = new OrigenDeOperacion("ven.documento", Guid.CreateVersion7());
        var d1 = new OrigenDeOperacion("ven.documento", Guid.CreateVersion7());
        Assert.True((await Aplicar(e, admin, cliente, d0, 30m)).EsCorrecto);
        Assert.True((await Aplicar(e, admin, cliente, d1, 25m)).EsCorrecto);
        _ = await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().RevertirAplicacionAsync(d0, CancellationToken.None));
        Assert.Equal(30m, await e.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_saldo_favor WHERE id = UUID_TO_BIN('{a}')"));
        Assert.Equal(5m, await e.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_saldo_favor WHERE id = UUID_TO_BIN('{b}')"));

        await using var retenido = await Retencion.TomarAsync(e, a);
        var d2 = new OrigenDeOperacion("ven.documento", Guid.CreateVersion7());
        var aplicar = Task.Run(() => Aplicar(e, admin, cliente, d2, 10m));
        await EsperarBloqueadasAsync(e, 1);

        // Mientras espera a A, quien aplica ya tiene B: tomó los saldos por identificador, no por fecha.
        Assert.True(await EstaBloqueadaAsync(e, b), "Aplicar debe bloquear los saldos por identificador (B antes que A).");

        var revertir = Task.Run(() => e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().RevertirAplicacionAsync(d1, CancellationToken.None)));
        await EsperarBloqueadasAsync(e, 2);
        await retenido.SoltarAsync();
        await Task.WhenAll(aplicar, revertir).WaitAsync(TimeSpan.FromSeconds(60));
        var aplicada = await aplicar;
        var revertida = await revertir;

        Assert.True(aplicada.EsCorrecto, aplicada.Error?.Mensaje);
        Assert.True(revertida.EsCorrecto, revertida.Error?.Mensaje);
        Assert.Equal(25m, revertida.Valor.Revertido);
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_FIN_004_aplicar_y_revertir_un_abono_con_saldos_en_orden_cruzado_no_se_interbloquean()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var supervisor = await e.UsuarioFinAsync("supervisor", PermisosDeFinanzas.AbonoAutorizarReversa);
        await e.SerieDeAbonosAsync(admin);
        var motivo = await e.MotivoDeReversaAsync(admin);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente de abono cruzado"), 100_000m, 30);

        // D1 (50) y D2 (20); el abono de 80 las paga y deja 10 a favor (F). Al cancelar D1 sus 50 pasan a saldo a favor (C), que se crea después de F.
        var venta1 = Guid.CreateVersion7();
        _ = await e.VentaConFolioAsync(admin, cliente, 50m, 1, documento: venta1, fecha: DateTimeOffset.UtcNow.AddDays(-3));
        _ = await e.VentaConFolioAsync(admin, cliente, 20m, 2);
        var abono = (await e.AbonarAsync(admin, cliente, 80m, excedente: ExcedenteDeAbono.SaldoFavor)).Valor;
        var f = abono.SaldoFavor!.Id;
        var cancelado = await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().CancelarDocumentoPorCobrarAsync(venta1, new OrigenDeOperacion("ven.cancelacion", venta1), CancellationToken.None));
        Assert.Equal(50m, cancelado.Valor.ASaldoFavor);
        var c = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fin_saldo_favor WHERE origen_tipo = 'fin.documento_cobrar'"));
        Assert.True(PorBytes(f, c) < 0, "La prueba necesita que F tenga el identificador menor.");
        // Por fecha F va antes que C; el orden de la reversa antigua era C y luego F: cruzado con el de aplicar.
        await e.EjecutarAsync($"UPDATE fin_saldo_favor SET creado_en = {CreadoHaceDias(e, 2)} WHERE id = UUID_TO_BIN('{f}')");
        await e.EjecutarAsync($"UPDATE fin_saldo_favor SET creado_en = {CreadoHaceDias(e, 1)} WHERE id = UUID_TO_BIN('{c}')");

        await using var retenido = await Retencion.TomarAsync(e, f);
        var aplicar = Task.Run(() => Aplicar(e, admin, cliente, new OrigenDeOperacion("ven.documento", Guid.CreateVersion7()), 5m));
        await EsperarBloqueadasAsync(e, 1);
        var revertir = Task.Run(() => e.ReversaAutorizadaAsync(admin, supervisor, abono.Id, motivo));
        await EsperarBloqueadasAsync(e, 2);
        await retenido.SoltarAsync();
        await Task.WhenAll(aplicar, revertir).WaitAsync(TimeSpan.FromSeconds(60));
        var aplicada = await aplicar;
        var negada = await revertir;

        // Primero la aplicación (entró antes a la línea): usó saldo del abono, así que la reversa se niega con su regla y no queda nada a medias.
        Assert.True(aplicada.EsCorrecto, aplicada.Error?.Mensaje);
        Assert.Equal("fin.abono.saldo_favor_usado", negada.Error!.Codigo);
        Assert.Equal("vigente", await e.ConsultarEscalarAsync<string>("SELECT estado FROM fin_abono"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }
}
