using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Finanzas.Aplicacion;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// SPEC-FIN-001 §5.1, orden de bloqueos (IT-043): un solo candado por cliente, siempre <c>fin_cliente_candado</c>, con o sin línea de crédito. Una conexión aparte retiene la fila;
/// cada operación que cambia o decide sobre el dinero del cliente debe quedar esperando, y termina al soltarla. Sin sueños ni azar.
/// </summary>
public sealed class CandadoDelClientePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    internal sealed class Retencion : IAsyncDisposable
    {
        private readonly MySqlConnection _conexion;
        private MySqlTransaction? _transaccion;

        private Retencion(MySqlConnection conexion, MySqlTransaction transaccion)
        {
            _conexion = conexion;
            _transaccion = transaccion;
        }

        /// <summary>Crea (si no existe) y toma con candado exclusivo la fila del cliente, como lo hace FIN.</summary>
        public static async Task<Retencion> TomarAsync(EscenarioDeSesion e, string cliente)
        {
            var conexion = new MySqlConnection(e.Cadena);
            await conexion.OpenAsync();
            var transaccion = await conexion.BeginTransactionAsync();
            await using var orden = new MySqlCommand(
                $"INSERT INTO fin_cliente_candado (empresa_id, tercero_id, creado_en) SELECT id, UUID_TO_BIN('{cliente}'), UTC_TIMESTAMP(3) FROM core_empresa LIMIT 1 ON DUPLICATE KEY UPDATE fin_cliente_candado.creado_en = fin_cliente_candado.creado_en",
                conexion, transaccion);
            _ = await orden.ExecuteNonQueryAsync();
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

    internal static async Task EsperarBloqueadasAsync(EscenarioDeSesion e, int esperas)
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

        Assert.Fail($"No llegaron a esperar {esperas} transacciones: la operación no tomó el candado del cliente.");
    }

    /// <summary>Con el candado retenido, la operación espera (no termina); al soltarlo termina.</summary>
    private static async Task EsperaAlCandadoAsync(EscenarioDeSesion e, string cliente, Func<Task> operacion)
    {
        await using var retenido = await Retencion.TomarAsync(e, cliente);
        var tarea = Task.Run(operacion);
        await EsperarBloqueadasAsync(e, 1);
        Assert.False(tarea.IsCompleted, "La operación terminó sin esperar el candado del cliente.");
        await retenido.SoltarAsync();
        await tarea.WaitAsync(TimeSpan.FromSeconds(60));
    }

    private sealed record Base(EscenarioDeSesion E, string Admin, string Supervisor, string Cliente, string Motivo, Guid Venta, Guid Abono, Guid DestinoDeFavor);

    private async Task<Base> PrepararAsync(bool conLinea)
    {
        var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var supervisor = await e.UsuarioFinAsync("supervisor", PermisosDeFinanzas.AbonoAutorizarReversa);
        await e.SerieDeAbonosAsync(admin);
        var motivo = await e.MotivoDeReversaAsync(admin);
        var cliente = await e.ClienteAsync(admin, "Cliente del candado");
        var venta = Guid.CreateVersion7();
        if (conLinea)
        {
            _ = await e.LineaOkAsync(admin, cliente, 100_000m, 30);
            _ = await e.VentaConFolioAsync(admin, cliente, 500m, 1, documento: venta, fecha: e.Reloj.Ahora.AddDays(-40));
        }

        var abono = await e.AbonarAsync(admin, cliente, 100m, excedente: conLinea ? null : ExcedenteDeAbono.SaldoFavor);
        Assert.True(abono.EsCorrecto, abono.Error?.Mensaje);
        var destino = Guid.CreateVersion7();
        var favor = await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().RegistrarAsync(Guid.Parse(cliente), new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), 100m, null, CancellationToken.None));
        Assert.True(favor.EsCorrecto, favor.Error?.Mensaje);
        var aplicado = await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().AplicarAsync(Guid.Parse(cliente), new OrigenDeOperacion("ven.documento", destino), 20m, CancellationToken.None));
        Assert.True(aplicado.EsCorrecto, aplicado.Error?.Mensaje);
        return new Base(e, admin, supervisor, cliente, motivo, venta, abono.Valor.Id, destino);
    }

    [Theory(Timeout = 180_000)]
    [InlineData("venta", true)]
    [InlineData("venta", false)]
    [InlineData("linea", true)]
    [InlineData("linea", false)]
    [InlineData("abono", true)]
    [InlineData("abono", false)]
    [InlineData("reversa", true)]
    [InlineData("reversa", false)]
    [InlineData("cancelacion", true)]
    [InlineData("devolucion", true)]
    [InlineData("favor-registrar", true)]
    [InlineData("favor-registrar", false)]
    [InlineData("favor-aplicar", true)]
    [InlineData("favor-aplicar", false)]
    [InlineData("favor-revertir", true)]
    [InlineData("favor-revertir", false)]
    [InlineData("aviso", true)]
    public async Task BR_FIN_004_toda_operacion_que_toca_el_dinero_del_cliente_espera_su_candado_con_linea_y_sin_ella(string operacion, bool conLinea)
    {
        var b = await PrepararAsync(conLinea);
        using var e = b.E;
        var tercero = Guid.Parse(b.Cliente);
        Func<Task> trabajo = operacion switch
        {
            "venta" => () => e.ConAutorizacionAsync(b.Admin, sp => sp.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(tercero, Guid.CreateVersion7(), 10m, DateTimeOffset.UtcNow, null, CancellationToken.None)),
            "linea" => () => e.LineaAsync(b.Admin, b.Cliente, 2_000m, 10, version: conLinea ? 1 : null),
            "abono" => () => e.AbonarAsync(b.Admin, b.Cliente, 10m, excedente: ExcedenteDeAbono.SaldoFavor),
            "reversa" => async () => _ = await e.RevertirAsync(b.Admin, b.Abono, b.Motivo, await e.AutorizacionDeReversaAsync(b.Admin, b.Supervisor, b.Abono)),
            "cancelacion" => () => e.ComoAsync(b.Admin, s => s.GetRequiredService<ICredito>().CancelarDocumentoPorCobrarAsync(b.Venta, new OrigenDeOperacion("ven.cancelacion", b.Venta), CancellationToken.None)),
            "devolucion" => () => e.ComoAsync(b.Admin, s => s.GetRequiredService<ICredito>().ReducirSaldoDeDocumentoAsync(b.Venta, 50m, new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), CancellationToken.None)),
            "favor-registrar" => () => e.ComoAsync(b.Admin, s => s.GetRequiredService<ISaldosFavor>().RegistrarAsync(tercero, new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), 5m, null, CancellationToken.None)),
            "favor-aplicar" => () => e.ComoAsync(b.Admin, s => s.GetRequiredService<ISaldosFavor>().AplicarAsync(tercero, new OrigenDeOperacion("ven.documento", Guid.CreateVersion7()), 5m, CancellationToken.None)),
            "favor-revertir" => () => e.ComoAsync(b.Admin, s => s.GetRequiredService<ISaldosFavor>().RevertirAplicacionAsync(new OrigenDeOperacion("ven.documento", b.DestinoDeFavor), CancellationToken.None)),
            "aviso" => () => e.EnOperacionAsync(s => s.GetRequiredService<TareasDeFinanzas>().AvisarClientesVencidosAsync(CancellationToken.None)),
            _ => throw new ArgumentOutOfRangeException(nameof(operacion)),
        };

        // La autorización de la reversa se prepara antes: pedirla no toca el candado y no debe contar como espera.
        if (operacion == "reversa")
        {
            var autorizacion = await e.AutorizacionDeReversaAsync(b.Admin, b.Supervisor, b.Abono);
            trabajo = async () => _ = await e.RevertirAsync(b.Admin, b.Abono, b.Motivo, autorizacion);
        }

        await EsperaAlCandadoAsync(e, b.Cliente, trabajo);
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Theory(Timeout = 180_000)]
    [InlineData("venta")]
    [InlineData("abono")]
    [InlineData("favor-aplicar")]
    public async Task BR_FIN_004_una_linea_que_nace_mientras_otra_operacion_tiene_el_candado_no_abre_un_segundo_camino(string operacion)
    {
        var b = await PrepararAsync(conLinea: false);
        using var e = b.E;
        var otro = await e.ClienteAsync(b.Admin, "Cliente que presta su línea");
        _ = await e.LineaOkAsync(b.Admin, otro, 100_000m, 30);
        var tercero = Guid.Parse(b.Cliente);

        await using var retenido = await Retencion.TomarAsync(e, b.Cliente);
        // La línea aparece en medio (como si otra operación la hubiera creado): quien llegue después sigue esperando el candado, no la fila de la línea.
        await e.EjecutarAsync($"UPDATE fin_linea_credito SET tercero_id = UUID_TO_BIN('{b.Cliente}') WHERE tercero_id = UUID_TO_BIN('{otro}')");
        Func<Task> trabajo = operacion switch
        {
            "venta" => () => e.VenderACreditoAsync(b.Admin, b.Cliente, 10m),
            "abono" => () => e.AbonarAsync(b.Admin, b.Cliente, 10m, excedente: ExcedenteDeAbono.SaldoFavor),
            _ => () => e.ComoAsync(b.Admin, s => s.GetRequiredService<ISaldosFavor>().AplicarAsync(tercero, new OrigenDeOperacion("ven.documento", Guid.CreateVersion7()), 5m, CancellationToken.None)),
        };
        var tarea = Task.Run(trabajo);
        await EsperarBloqueadasAsync(e, 1);
        Assert.False(tarea.IsCompleted, "Con la línea ya creada la operación pasó por encima del candado.");
        await retenido.SoltarAsync();
        await tarea.WaitAsync(TimeSpan.FromSeconds(60));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_004_si_la_reversa_falla_despues_de_consumir_la_autorizacion_por_un_identificador_repetido_la_autorizacion_queda_disponible()
    {
        var b = await PrepararAsync(conLinea: true);
        using var e = b.E;
        var otro = (await e.AbonarAsync(b.Admin, b.Cliente, 50m)).Valor.Id;
        var saldoAntes = await e.SaldoAsync(Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fin_documento_cobrar")));
        var reversa = Guid.CreateVersion7();
        Assert.True((await e.ReversaAutorizadaAsync(b.Admin, b.Supervisor, b.Abono, b.Motivo, reversa)).EsCorrecto);
        var documento = Guid.Parse(await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fin_documento_cobrar"));
        var saldoTrasPrimera = await e.SaldoAsync(documento);
        Assert.True(saldoTrasPrimera > saldoAntes);

        var autorizacion = await e.AutorizacionDeReversaAsync(b.Admin, b.Supervisor, otro);
        var falla = await e.RevertirAsync(b.Admin, otro, b.Motivo, autorizacion, reversa);

        Assert.False(falla.EsCorrecto);
        Assert.Equal(saldoTrasPrimera, await e.SaldoAsync(documento));
        Assert.Equal("vigente", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_abono WHERE id = UUID_TO_BIN('{otro}')"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM core_autorizacion WHERE id = UUID_TO_BIN('{autorizacion}') AND usada_en IS NULL"));
        var bien = await e.RevertirAsync(b.Admin, otro, b.Motivo, autorizacion, Guid.CreateVersion7());
        Assert.True(bien.EsCorrecto, bien.Error?.Mensaje);
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }
}
