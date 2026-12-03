using Microsoft.Extensions.DependencyInjection;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>SPEC-FIN-001 §5.1, «Saldos a favor» (IT-043, criterios 5 y 7): ISaldosFavor con una sesión real.</summary>
public sealed class SaldosFavorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static Task<Plataforma.Compartido.Resultado<SaldoFavorRegistrado>> Registrar(EscenarioDeSesion e, string token, string cliente, OrigenDeOperacion origen, decimal importe) =>
        e.ComoAsync(token, s => s.GetRequiredService<ISaldosFavor>().RegistrarAsync(Guid.Parse(cliente), origen, importe, null, CancellationToken.None));

    private static Task<Plataforma.Compartido.Resultado<SaldoFavorAplicado>> Aplicar(EscenarioDeSesion e, string token, string cliente, OrigenDeOperacion destino, decimal importe) =>
        e.ComoAsync(token, s => s.GetRequiredService<ISaldosFavor>().AplicarAsync(Guid.Parse(cliente), destino, importe, CancellationToken.None));

    [Fact(Timeout = 120_000)]
    public async Task FR_FIN_012_se_registra_una_vez_por_origen_y_se_aplica_del_mas_antiguo_al_mas_reciente()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var cliente = await e.ClienteAsync(admin, "Cliente con saldo");
        var origenViejo = new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7());
        var viejo = await Registrar(e, admin, cliente, origenViejo, 50m);
        var repetido = await Registrar(e, admin, cliente, origenViejo, 50m);
        var distinto = await Registrar(e, admin, cliente, origenViejo, 51m);
        _ = await Registrar(e, admin, cliente, new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), 100m);

        Assert.Equal(viejo.Valor.SaldoFavorId, repetido.Valor.SaldoFavorId);
        Assert.Equal("fin.saldo_favor.ya_registrado", distinto.Error!.Codigo);
        Assert.Equal(2, await e.ContarAsync("fin_saldo_favor"));

        var destino = new OrigenDeOperacion("ven.documento", Guid.CreateVersion7());
        var aplicado = await Aplicar(e, admin, cliente, destino, 80m);
        Assert.Equal(80m, aplicado.Valor.Aplicado);
        Assert.Equal(70m, aplicado.Valor.SaldoRestante);
        var consulta = await e.ComoAsync(admin, async s => Plataforma.Compartido.Resultado.Correcto(await s.GetRequiredService<ISaldosFavor>().ConsultarAsync(Guid.Parse(cliente), CancellationToken.None)));
        Assert.Equal(70m, consulta.Valor.SaldoTotal);
        Assert.Equal(["agotado", "vigente"], consulta.Valor.Saldos.Select(s => s.Estado));
        Assert.Equal(0m, consulta.Valor.Saldos[0].Saldo);
        Assert.Equal(70m, consulta.Valor.Saldos[1].Saldo);

        // Idempotente por destino; con otro importe es otra operación.
        Assert.Equal(80m, (await Aplicar(e, admin, cliente, destino, 80m)).Valor.Aplicado);
        Assert.Equal("fin.saldo_favor.destino_con_datos_distintos", (await Aplicar(e, admin, cliente, destino, 10m)).Error!.Codigo);
        var corto = await Aplicar(e, admin, cliente, new OrigenDeOperacion("ven.documento", Guid.CreateVersion7()), 71m);
        Assert.Equal("fin.saldo_favor.insuficiente", corto.Error!.Codigo);
        Assert.Equal(70m, Convert.ToDecimal(corto.Error.Datos!["disponible"]));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.saldo_favor.movido' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.movimiento')) = 'aplicacion'"));

        // La reversa devuelve el saldo sin editar la fila original, y repetirla no falla.
        var revertida = await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().RevertirAplicacionAsync(destino, CancellationToken.None));
        Assert.Equal(80m, revertida.Valor.Revertido);
        Assert.Equal(0m, (await e.ComoAsync(admin, s => s.GetRequiredService<ISaldosFavor>().RevertirAplicacionAsync(destino, CancellationToken.None))).Valor.Revertido);
        Assert.Equal(150m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_saldo_favor"));
        Assert.Equal(2, await e.ContarAsync("fin_saldo_favor_aplicacion", "compensa_a_id IS NOT NULL"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_FIN_012_el_publico_en_general_no_tiene_saldo_a_favor_y_dos_ventas_no_gastan_lo_mismo()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        var cliente = await e.ClienteAsync(admin, "Cliente con saldo");
        var publico = await e.EnOperacionAsync(s => s.GetRequiredService<Plataforma.Terceros.Contratos.ITerceros>().PublicoEnGeneralAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None));
        Assert.Equal("fin.saldo_favor.cliente_no_valido", (await Registrar(e, admin, publico.Id.ToString(), new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), 10m)).Error!.Codigo);
        _ = await Registrar(e, admin, cliente, new OrigenDeOperacion("ven.devolucion", Guid.CreateVersion7()), 100m);

        var resultados = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Aplicar(e, admin, cliente, new OrigenDeOperacion("ven.documento", Guid.CreateVersion7()), 60m)));

        Assert.Equal(1, resultados.Count(r => r.EsCorrecto));
        Assert.All(resultados.Where(r => !r.EsCorrecto), r => Assert.Equal("fin.saldo_favor.insuficiente", r.Error!.Codigo));
        Assert.Equal(40m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_saldo_favor"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }
}
