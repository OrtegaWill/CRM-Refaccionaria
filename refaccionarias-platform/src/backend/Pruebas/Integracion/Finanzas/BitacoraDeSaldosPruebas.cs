using Microsoft.Extensions.DependencyInjection;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>BR-CORE-003 en FIN (IT-211): cada saldo a favor movido y cada reducción por devolución dejan su entrada con el valor anterior y el nuevo.</summary>
public sealed class BitacoraDeSaldosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>Entradas de bitácora de ese saldo a favor, con ese cambio de saldo.</summary>
    private static Task<long> EntradasAsync(EscenarioDeSesion e, Guid saldo, string accion, decimal antes, decimal despues) =>
        e.ContarAsync(
            "core_bitacora",
            FormattableString.Invariant($"entidad = 'fin_saldo_favor' AND entidad_id = UUID_TO_BIN('{saldo}') AND accion = '{accion}' AND CAST(valores_anteriores->>'$.saldo' AS DECIMAL(14,2)) = {antes} AND CAST(valores_nuevos->>'$.saldo' AS DECIMAL(14,2)) = {despues}"));

    private static async Task<Guid> RegistrarAsync(EscenarioDeSesion e, string token, string cliente, decimal importe) =>
        (await e.ComoAsync(token, s => s.GetRequiredService<ISaldosFavor>().RegistrarAsync(Guid.Parse(cliente), new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), importe, null, CancellationToken.None))).Valor.SaldoFavorId;

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_003_aplicar_y_revertir_dos_saldos_a_favor_anota_una_entrada_por_saldo_con_su_valor_anterior_y_nuevo()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var cliente = await e.ClienteAsync(admin, "Cliente con dos saldos");
        var viejo = await RegistrarAsync(e, admin, cliente, 50m);
        var nuevo = await RegistrarAsync(e, admin, cliente, 100m);
        var destino = new OrigenDeOperacion("ven.documento", Guid.CreateVersion7());

        Assert.True((await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().AplicarAsync(Guid.Parse(cliente), destino, 80m, CancellationToken.None))).EsCorrecto);

        Assert.Equal(1, await EntradasAsync(e, viejo, "aplicar", 50m, 0m));
        Assert.Equal(1, await EntradasAsync(e, nuevo, "aplicar", 100m, 70m));
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'fin_saldo_favor' AND accion = 'aplicar'"));

        Assert.True((await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().RevertirAplicacionAsync(destino, CancellationToken.None))).EsCorrecto);
        _ = await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().RevertirAplicacionAsync(destino, CancellationToken.None));

        Assert.Equal(1, await EntradasAsync(e, viejo, "revertir_aplicacion", 0m, 50m));
        Assert.Equal(1, await EntradasAsync(e, nuevo, "revertir_aplicacion", 70m, 100m));
        Assert.Equal(2, await e.ContarAsync("core_bitacora", "entidad = 'fin_saldo_favor' AND accion = 'revertir_aplicacion'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_003_la_reversa_de_un_abono_anota_el_saldo_a_favor_que_consume()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var supervisor = await e.UsuarioFinAsync("supervisor", EscenarioFinanzas.Todos);
        await e.SerieDeAbonosAsync(admin);
        var motivo = await e.MotivoDeReversaAsync(admin);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente con excedente"), 10_000m, 30);
        _ = await e.VentaConFolioAsync(admin, cliente, 500m, 1);
        var abono = await e.AbonarAsync(admin, cliente, 700m, excedente: ExcedenteDeAbono.SaldoFavor);
        Assert.True(abono.EsCorrecto, abono.Error?.Mensaje);
        var favor = abono.Valor.SaldoFavor!.Id;

        var revertido = await e.ReversaAutorizadaAsync(admin, supervisor, abono.Valor.Id, motivo);

        Assert.True(revertido.EsCorrecto, revertido.Error?.Mensaje);
        Assert.Equal(1, await EntradasAsync(e, favor, "revertir_abono", 200m, 0m));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "accion = 'revertir_abono' AND autorizacion_id IS NOT NULL"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_003_la_devolucion_a_credito_anota_el_saldo_anterior_el_nuevo_y_el_origen_una_sola_vez()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        await e.SerieDeAbonosAsync(admin);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente que devuelve"), 10_000m, 30);
        var venta = Guid.CreateVersion7();
        var doc = await e.VentaConFolioAsync(admin, cliente, 500m, 1, documento: venta);
        var origen = new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7());
        Task<Plataforma.Compartido.Resultado<SaldoReducido>> Devolver() => e.ComoAsync(admin, s => s.GetRequiredService<ICredito>().ReducirSaldoDeDocumentoAsync(venta, 120m, origen, CancellationToken.None));

        Assert.True((await Devolver()).EsCorrecto);
        Assert.True((await Devolver()).EsCorrecto);

        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'fin_documento_cobrar' AND accion = 'devolucion'"));
        Assert.Equal(1, await e.ContarAsync(
            "core_bitacora",
            $"entidad = 'fin_documento_cobrar' AND entidad_id = UUID_TO_BIN('{doc.DocumentoPorCobrarId}') AND accion = 'devolucion' AND CAST(valores_anteriores->>'$.saldo' AS DECIMAL(14,2)) = 500 "
            + $"AND CAST(valores_nuevos->>'$.saldo' AS DECIMAL(14,2)) = 380 AND valores_nuevos->>'$.origen_tipo' = 'ven.devolucion' AND valores_nuevos->>'$.origen_id' = '{origen.Id}'"));
    }
}
