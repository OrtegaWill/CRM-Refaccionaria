using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// SPEC-FIN-002 sec. 8 (IT-808, cierra M2 de IT-787): todo lo que mueve dinero del proveedor toma primero el candado del proveedor y despues documentos, pagos y saldos a favor. Cada caso retiene
/// la fila del candado con una conexion aparte, lanza la operacion, espera a que quede en LOCK WAIT y sondea con FOR UPDATE NOWAIT las demas filas: deben estar libres (3572 = la operacion las tomo antes).
/// </summary>
public sealed class OrdenDeBloqueosProveedorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string RutaPagos = "/api/v1/fin/pagos-proveedor";

    private sealed record Mundo(EscenarioDeSesion E, string Admin, string Supervisor, string Proveedor, string Forma, string Motivo);

    private async Task<Mundo> PrepararAsync()
    {
        var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioCxpAsync("admin", PorPagarEscenario.Todos);
        var supervisor = await e.UsuarioCxpAsync("supervisor", PermisosDeFinanzas.CxpAutorizarReversa);
        await e.SerieAsync(admin, "fin.pago_proveedor");
        var forma = await e.PublicarAsync("/api/v1/core/catalogos/motivos", admin, new { clave = "TRF", descripcion = "Transferencia ficticia", tipo = "formaPagoProveedor" });
        Assert.True(forma.Estado == HttpStatusCode.Created, forma.Texto);
        var motivo = await e.PublicarAsync("/api/v1/core/catalogos/motivos", admin, new { clave = "ERR", descripcion = "Pago capturado por error", tipo = "reversaPagoProveedor" });
        Assert.True(motivo.Estado == HttpStatusCode.Created, motivo.Texto);
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio de Bloqueos");
        return new Mundo(e, admin, supervisor, proveedor, forma.Propiedad("id")!, motivo.Propiedad("id")!);
    }

    private static string Gu(object id) => $"UUID_TO_BIN('{id}')";

    private static Task<RespuestaHttp> PagarAsync(Mundo m, decimal importe, object[]? aplicaciones = null)
    {
        var cuerpo = new Dictionary<string, object?>
        {
            ["pagoId"] = Guid.CreateVersion7(),
            ["proveedorId"] = m.Proveedor,
            ["formaPagoId"] = m.Forma,
            ["referencia"] = "REF-ficticia-808",
            ["importe"] = importe,
        };
        if (aplicaciones is not null)
        {
            cuerpo["aplicaciones"] = aplicaciones;
        }

        return m.E.PublicarAsync(RutaPagos, m.Admin, cuerpo);
    }

    private static Task<RespuestaHttp> RevertirAsync(Mundo m, string pago, Guid? autorizacion) =>
        m.E.PublicarAsync($"{RutaPagos}/{pago}/revertir", m.Admin, new { operacionId = Guid.CreateVersion7(), motivoId = m.Motivo, version = 1, autorizacionId = autorizacion });

    private static async Task<Guid> AutorizacionAsync(Mundo m, string pago)
    {
        var pide = await RevertirAsync(m, pago, null);
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        var solicitud = Guid.Parse(pide.Propiedad("solicitudId")!);
        await m.E.AprobarAsync(m.Supervisor, solicitud);
        return solicitud;
    }

    private static Task<decimal> SaldoDocumentoAsync(Mundo m, Guid documento) => m.E.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_documento_pagar WHERE id = {Gu(documento)}");

    private sealed class Retencion : IAsyncDisposable
    {
        private readonly MySqlConnection _conexion;
        private MySqlTransaction? _transaccion;

        private Retencion(MySqlConnection conexion, MySqlTransaction transaccion)
        {
            _conexion = conexion;
            _transaccion = transaccion;
        }

        public static async Task<Retencion> TomarAsync(EscenarioDeSesion e, string proveedor)
        {
            var conexion = new MySqlConnection(e.Cadena);
            await conexion.OpenAsync();
            var transaccion = await conexion.BeginTransactionAsync();
            await using var orden = new MySqlCommand(
                $"INSERT INTO fin_proveedor_candado (empresa_id, tercero_id, creado_en) SELECT id, {Gu(proveedor)}, {e.AhoraSql()} FROM core_empresa LIMIT 1 "
                + "ON DUPLICATE KEY UPDATE fin_proveedor_candado.creado_en = fin_proveedor_candado.creado_en", conexion, transaccion);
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

    /// <summary>Intenta tomar la fila sin esperar: true si alguien mas la tiene bloqueada (error 3572 de MySQL).</summary>
    private static async Task<bool> EstaBloqueadaAsync(EscenarioDeSesion e, string tabla, Guid id)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        try
        {
            await using var orden = new MySqlCommand($"SELECT id FROM {tabla} WHERE id = {Gu(id)} FOR UPDATE NOWAIT", conexion, transaccion);
            var fila = await orden.ExecuteScalarAsync();
            Assert.NotNull(fila);
            return false;
        }
        catch (MySqlException ex) when (ex.Number == 3572)
        {
            return true;
        }
    }

    private static async Task AssertLibresAsync(EscenarioDeSesion e, string tabla, params Guid[] ids)
    {
        foreach (var id in ids)
        {
            Assert.False(await EstaBloqueadaAsync(e, tabla, id), $"La operacion tomo la fila {id} de {tabla} antes del candado del proveedor.");
        }
    }

    /// <summary>Retiene el candado, lanza la operacion, espera su LOCK WAIT, comprueba las filas libres, suelta y devuelve el resultado de la operacion.</summary>
    private static async Task<T> ConCandadoRetenidoAsync<T>(EscenarioDeSesion e, string proveedor, Func<Task<T>> operacion, Func<Task> sonda)
    {
        Task<T> tarea;
        await using (var retenido = await Retencion.TomarAsync(e, proveedor))
        {
            tarea = Task.Run(operacion);
            try
            {
                await CandadoDelClientePruebas.EsperarBloqueadasAsync(e, 1);
                Assert.False(tarea.IsCompleted, "La operacion termino sin esperar el candado del proveedor.");
                await sonda();
            }
            finally
            {
                await retenido.SoltarAsync();
            }
        }

        return await tarea.WaitAsync(TimeSpan.FromSeconds(60));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_FIN_002_8_registrar_un_pago_espera_el_candado_del_proveedor_sin_tomar_el_documento()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var doc = await e.DocumentoAsync(m.Admin, m.Proveedor, 1160.43m, "F-808-1", PorPagarEscenario.Base.AddDays(5));

        var r = await ConCandadoRetenidoAsync(e, m.Proveedor, () => PagarAsync(m, 1160.43m, [new { documentoPorPagarId = doc, importe = 1160.43m }]),
            () => AssertLibresAsync(e, "fin_documento_pagar", doc));

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal(0m, await SaldoDocumentoAsync(m, doc));
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_FIN_002_8_registrar_un_pago_automatico_espera_el_candado_sin_tomar_los_documentos()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var uno = await e.DocumentoAsync(m.Admin, m.Proveedor, 1160.43m, "F-808-2A", PorPagarEscenario.Base.AddDays(5));
        var dos = await e.DocumentoAsync(m.Admin, m.Proveedor, 580.21m, "F-808-2B", PorPagarEscenario.Base.AddDays(6));

        var r = await ConCandadoRetenidoAsync(e, m.Proveedor, () => PagarAsync(m, 1740.64m),
            () => AssertLibresAsync(e, "fin_documento_pagar", uno, dos));

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal(0m, await SaldoDocumentoAsync(m, uno));
        Assert.Equal(0m, await SaldoDocumentoAsync(m, dos));
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_FIN_002_8_revertir_un_pago_espera_el_candado_sin_tomar_el_pago_ni_el_documento()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var doc = await e.DocumentoAsync(m.Admin, m.Proveedor, 1160.43m, "F-808-3", PorPagarEscenario.Base.AddDays(5));
        var pago = await PagarAsync(m, 1160.43m);
        Assert.Equal(HttpStatusCode.Created, pago.Estado);
        var pagoId = pago.Propiedad("id")!;
        var autorizacion = await AutorizacionAsync(m, pagoId);

        var r = await ConCandadoRetenidoAsync(e, m.Proveedor, () => RevertirAsync(m, pagoId, autorizacion), async () =>
        {
            await AssertLibresAsync(e, "fin_pago_proveedor", Guid.Parse(pagoId));
            await AssertLibresAsync(e, "fin_documento_pagar", doc);
        });

        Assert.True(r.Estado is HttpStatusCode.OK or HttpStatusCode.Created, r.Texto);
        Assert.Equal(1160.43m, await SaldoDocumentoAsync(m, doc));
        await e.AssertSaldosIgualesAlLibroAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_FIN_002_8_aplicar_un_saldo_a_favor_espera_el_candado_sin_tomar_el_documento_ni_el_saldo()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var doc = await e.DocumentoAsync(m.Admin, m.Proveedor, 1160.43m, "F-808-4", PorPagarEscenario.Base.AddDays(5));
        var favorR = await e.ComoAsync(m.Admin, s => s.GetRequiredService<IPorPagar>().RegistrarSaldoFavorAsync(
            Guid.Parse(m.Proveedor), new OrigenDeOperacion("com.nota_credito_proveedor", Guid.CreateVersion7()), 116.27m, CancellationToken.None));
        Assert.True(favorR.EsCorrecto, favorR.Error?.Codigo);
        var favor = favorR.Valor.SaldoFavorId;

        var r = await ConCandadoRetenidoAsync(
            e, m.Proveedor,
            () => e.PublicarAsync("/api/v1/fin/saldos-favor-proveedor/aplicar", m.Admin, new { operacionId = Guid.CreateVersion7(), saldoFavorId = favor, documentoPorPagarId = doc, importe = 116.27m }),
            async () =>
            {
                await AssertLibresAsync(e, "fin_documento_pagar", doc);
                await AssertLibresAsync(e, "fin_saldo_favor_proveedor", favor);
            });

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal(1044.16m, await SaldoDocumentoAsync(m, doc));
        Assert.Equal(0m, await e.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_saldo_favor_proveedor WHERE id = {Gu(favor)}"));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_FIN_002_8_cancelar_un_documento_por_pagar_espera_el_candado_sin_tomar_el_documento()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var origen = new OrigenDeOperacion("com.documento_proveedor", Guid.CreateVersion7());
        var registrado = await e.RegistrarAsync(m.Admin, m.Proveedor, 1160.43m, origen, "F-808-5");
        Assert.True(registrado.EsCorrecto, registrado.Error?.Codigo);
        var doc = registrado.Valor.DocumentoPorPagarId;

        var r = await ConCandadoRetenidoAsync(e, m.Proveedor, () => e.CancelarAsync(m.Admin, origen), () => AssertLibresAsync(e, "fin_documento_pagar", doc));

        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        Assert.Equal("cancelado", await e.ConsultarEscalarAsync<string>($"SELECT estado FROM fin_documento_pagar WHERE id = {Gu(doc)}"));
    }
}
