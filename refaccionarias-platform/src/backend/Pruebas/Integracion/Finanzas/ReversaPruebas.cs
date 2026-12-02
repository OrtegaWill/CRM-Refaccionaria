using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>SPEC-FIN-001 §5.1, «Reversa de un abono» y «Aplicación por un documento ajeno» (IT-043, criterios 4 y 6).</summary>
public sealed class ReversaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private async Task<(EscenarioDeSesion E, string Admin, string Supervisor, string Cliente, string Motivo)> BaseAsync()
    {
        var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var supervisor = await e.UsuarioFinAsync("supervisor", PermisosDeFinanzas.AbonoAutorizarReversa);
        await e.SerieDeAbonosAsync(admin);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente de reversas"), 100_000m, 30);
        return (e, admin, supervisor, cliente, await e.MotivoDeReversaAsync(admin));
    }

    private static Task<Resultado<AbonoRevertido>> DirectaAsync(EscenarioDeSesion e, string token, Guid abono, string motivo, Guid reversa, int? version = null) =>
        e.ComoAsync(token, s => s.GetRequiredService<IAbonos>().RevertirAsync(
            abono, Guid.Parse(motivo), Guid.CreateVersion7(), new OrigenDeOperacion("fin.abono", reversa), DateTimeOffset.UtcNow, CancellationToken.None, version));

    [Fact(Timeout = 120_000)]
    public async Task AC_FIN_04_la_reversa_pide_autorizacion_deja_cada_documento_como_estaba_y_retira_el_saldo_a_favor_que_genero()
    {
        var (e, admin, supervisor, cliente, motivo) = await BaseAsync();
        using var escenario = e;
        var viejo = await e.VentaConFolioAsync(admin, cliente, 500m, 1, fecha: DateTimeOffset.UtcNow.AddDays(-5));
        var nuevo = await e.VentaConFolioAsync(admin, cliente, 300m, 2);
        var abono = (await e.AbonarAsync(admin, cliente, 900m, excedente: ExcedenteDeAbono.SaldoFavor)).Valor;
        Assert.Equal(100m, abono.SaldoFavor!.Importe);

        var pide = await e.ConAutorizacionAsync(admin, s => s.GetRequiredService<IAbonos>().RevertirAsync(
            abono.Id, Guid.Parse(motivo), null, new OrigenDeOperacion("fin.abono", Guid.CreateVersion7()), DateTimeOffset.UtcNow, CancellationToken.None));
        Assert.Equal("fin.abono.autorizar_reversa", pide.Solicitud!.Accion);
        Assert.Equal(900m, pide.Solicitud.ValorSolicitado);
        Assert.Equal(0m, pide.Solicitud.LimiteUsuario);
        await e.AprobarAsync(supervisor, pide.Solicitud.SolicitudId);

        var reversaId = Guid.CreateVersion7();
        var revertido = await e.RevertirAsync(admin, abono.Id, motivo, pide.Solicitud.SolicitudId, reversaId);

        Assert.True(revertido.EsCorrecto, revertido.Error?.Mensaje);
        Assert.Equal("revertido", revertido.Valor.Estado);
        Assert.Equal(900m, revertido.Valor.ImporteRevertido);
        Assert.Equal(500m, await e.SaldoAsync(viejo.DocumentoPorCobrarId));
        Assert.Equal(300m, await e.SaldoAsync(nuevo.DocumentoPorCobrarId));
        Assert.Equal(0m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_saldo_favor"));
        Assert.Equal("revertido", await e.ConsultarEscalarAsync<string>("SELECT estado FROM fin_abono"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.abono.revertido'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin_abono' AND accion = 'revertir'"));
        await e.AssertSaldosIgualesALosMovimientosAsync();

        // Una sola vez: la misma reversa repetida devuelve lo mismo sin tocar nada; otra reversa del mismo abono es 409.
        var repetida = await DirectaAsync(e, admin, abono.Id, motivo, reversaId);
        Assert.True(repetida.EsCorrecto, repetida.Error?.Mensaje);
        Assert.Equal(900m, repetida.Valor.ImporteRevertido);
        var otra = await DirectaAsync(e, admin, abono.Id, motivo, Guid.CreateVersion7());
        Assert.Equal("fin.abono.ya_revertido", otra.Error!.Codigo);
        Assert.Equal(500m, await e.SaldoAsync(viejo.DocumentoPorCobrarId));
        Assert.Equal(2, await e.ContarAsync("fin_abono_aplicacion", "tipo = 'reversa'"));
        Assert.Equal(1, await e.ContarAsync("fin_saldo_favor_aplicacion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_FIN_04_dos_reversas_a_la_vez_del_mismo_abono_solo_revierten_una_vez()
    {
        var (e, admin, _, cliente, motivo) = await BaseAsync();
        using var escenario = e;
        var doc = await e.VentaConFolioAsync(admin, cliente, 500m, 1);
        var abono = (await e.AbonarAsync(admin, cliente, 400m)).Valor;

        var resultados = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => DirectaAsync(e, admin, abono.Id, motivo, Guid.CreateVersion7())));

        Assert.Equal(1, resultados.Count(r => r.EsCorrecto));
        Assert.All(resultados.Where(r => !r.EsCorrecto), r => Assert.Equal("fin.abono.ya_revertido", r.Error!.Codigo));
        Assert.Equal(500m, await e.SaldoAsync(doc.DocumentoPorCobrarId));
        Assert.Equal(1, await e.ContarAsync("fin_abono_aplicacion", "tipo = 'reversa'"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_FIN_04_si_el_saldo_a_favor_del_abono_ya_se_uso_se_niega_y_no_cambia_nada()
    {
        var (e, admin, _, cliente, motivo) = await BaseAsync();
        using var escenario = e;
        var doc = await e.VentaConFolioAsync(admin, cliente, 200m, 1);
        var abono = (await e.AbonarAsync(admin, cliente, 300m, excedente: ExcedenteDeAbono.SaldoFavor)).Valor;
        var venta = new OrigenDeOperacion("ven.documento", Guid.CreateVersion7());
        var aplicada = await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().AplicarAsync(Guid.Parse(cliente), venta, 30m, CancellationToken.None));
        Assert.True(aplicada.EsCorrecto);

        var niega = await DirectaAsync(e, admin, abono.Id, motivo, Guid.CreateVersion7());

        Assert.Equal("fin.abono.saldo_favor_usado", niega.Error!.Codigo);
        Assert.Equal(30m, Convert.ToDecimal(niega.Error.Datos!["usado"]));
        Assert.Equal(0m, await e.SaldoAsync(doc.DocumentoPorCobrarId));
        Assert.Equal("vigente", await e.ConsultarEscalarAsync<string>("SELECT estado FROM fin_abono"));
        Assert.Equal(0, await e.ContarAsync("fin_abono_aplicacion", "tipo = 'reversa'"));

        // Deshecha la venta que lo usó, la reversa procede.
        Assert.Equal(30m, (await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().RevertirAplicacionAsync(venta, CancellationToken.None))).Valor.Revertido);
        var procede = await DirectaAsync(e, admin, abono.Id, motivo, Guid.CreateVersion7());
        Assert.True(procede.EsCorrecto, procede.Error?.Mensaje);
        Assert.Equal(200m, await e.SaldoAsync(doc.DocumentoPorCobrarId));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_145_5_la_reversa_exige_la_version_del_abono()
    {
        var (e, admin, _, cliente, motivo) = await BaseAsync();
        using var escenario = e;
        _ = await e.VentaConFolioAsync(admin, cliente, 200m, 1);
        var abono = (await e.AbonarAsync(admin, cliente, 100m)).Valor;

        var vieja = await DirectaAsync(e, admin, abono.Id, motivo, Guid.CreateVersion7(), version: 7);
        Assert.Equal("core.version_obsoleta", vieja.Error!.Codigo);
        var buena = await DirectaAsync(e, admin, abono.Id, motivo, Guid.CreateVersion7(), version: 1);
        Assert.True(buena.EsCorrecto, buena.Error?.Mensaje);
        Assert.Equal("core.no_existe", (await DirectaAsync(e, admin, Guid.CreateVersion7(), motivo, Guid.CreateVersion7())).Error!.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_FIN_06_una_devolucion_reduce_la_deuda_hasta_el_saldo_y_es_idempotente_por_origen()
    {
        var (e, admin, _, cliente, _) = await BaseAsync();
        using var escenario = e;
        var venta = Guid.CreateVersion7();
        var doc = await e.VentaConFolioAsync(admin, cliente, 500m, 1, documento: venta);
        _ = await e.AbonarAsync(admin, cliente, 100m);
        var origen = new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7());

        var uno = await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().ReducirSaldoDeDocumentoAsync(venta, 450m, origen, CancellationToken.None));
        Assert.True(uno.EsCorrecto, uno.Error?.Mensaje);
        Assert.Equal(400m, uno.Valor.Reducido);
        Assert.Equal(0m, uno.Valor.Saldo);

        var repetida = await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().ReducirSaldoDeDocumentoAsync(venta, 450m, origen, CancellationToken.None));
        Assert.Equal(400m, repetida.Valor.Reducido);
        var otra = await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().ReducirSaldoDeDocumentoAsync(venta, 50m, new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), CancellationToken.None));
        Assert.Equal(0m, otra.Valor.Reducido);
        Assert.Equal(0m, await e.SaldoAsync(doc.DocumentoPorCobrarId));
        Assert.Equal("fin.documento_cobrar.no_existe", (await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().ReducirSaldoDeDocumentoAsync(Guid.CreateVersion7(), 5m, origen, CancellationToken.None))).Error!.Codigo);
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.aplicacion.registrada'"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_FIN_06_cancelar_la_venta_cancela_el_documento_y_pasa_lo_abonado_a_saldo_a_favor_una_sola_vez()
    {
        var (e, admin, _, cliente, motivo) = await BaseAsync();
        using var escenario = e;
        var venta = Guid.CreateVersion7();
        var doc = await e.VentaConFolioAsync(admin, cliente, 1_000m, 1, documento: venta);
        var abono = (await e.AbonarAsync(admin, cliente, 400m)).Valor;
        var origen = new OrigenDeOperacion("ven.cancelacion", Guid.CreateVersion7());

        var cancelado = await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().CancelarDocumentoPorCobrarAsync(venta, origen, CancellationToken.None));
        var repetido = await e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().CancelarDocumentoPorCobrarAsync(venta, origen, CancellationToken.None));

        Assert.True(cancelado.EsCorrecto, cancelado.Error?.Mensaje);
        Assert.Equal(600m, cancelado.Valor.SaldoCancelado);
        Assert.Equal(400m, cancelado.Valor.ASaldoFavor);
        Assert.Equal(cancelado.Valor, repetido.Valor);
        Assert.Equal("cancelado", await e.ConsultarEscalarAsync<string>("SELECT estado FROM fin_documento_cobrar"));
        Assert.Equal(0m, await e.SaldoAsync(doc.DocumentoPorCobrarId));
        Assert.Equal(400m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_saldo_favor WHERE origen_tipo = 'fin.documento_cobrar'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.aplicacion.registrada'"));
        await e.AssertSaldosIgualesALosMovimientosAsync();

        // Revertir ese abono retira el saldo a favor que dejó la cancelación, si no se usó.
        var reversa = await DirectaAsync(e, admin, abono.Id, motivo, Guid.CreateVersion7());
        Assert.True(reversa.EsCorrecto, reversa.Error?.Mensaje);
        Assert.Equal(0m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_saldo_favor"));
        Assert.Equal(0m, await e.SaldoAsync(doc.DocumentoPorCobrarId));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }
}
