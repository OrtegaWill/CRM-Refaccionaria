using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>SPEC-FIN-001 §5.1, «Abono» (IT-043, criterios 1, 3 y 5): IAbonos con una sesión real, contra MySQL.</summary>
public sealed class AbonosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private async Task<(EscenarioDeSesion E, string Admin, string Cliente)> BaseAsync(decimal limite = 100_000m)
    {
        var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioFinAsync("admin");
        await e.SerieDeAbonosAsync(admin);
        var cliente = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Cliente de abonos"), limite, 30);
        return (e, admin, cliente);
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_FIN_03_AC_FIN_03_un_abono_se_reparte_por_antiguedad_o_exacto()
    {
        var (e, admin, cliente) = await BaseAsync();
        using var escenario = e;
        var viejo = await e.VentaConFolioAsync(admin, cliente, 500m, 1, fecha: DateTimeOffset.UtcNow.AddDays(-10));
        var nuevo = await e.VentaConFolioAsync(admin, cliente, 300m, 2);

        var porAntiguedad = await e.AbonarAsync(admin, cliente, 600m);

        Assert.True(porAntiguedad.EsCorrecto, porAntiguedad.Error?.Mensaje);
        Assert.Equal(0m, await e.SaldoAsync(viejo.DocumentoPorCobrarId));
        Assert.Equal(200m, await e.SaldoAsync(nuevo.DocumentoPorCobrarId));
        Assert.Equal(200m, porAntiguedad.Valor.SaldoRestanteDelCliente);
        Assert.Equal(["S1V-0001", "S1V-0002"], porAntiguedad.Valor.Aplicaciones.Select(a => a.Folio));
        Assert.Matches("^AB-\\d{5}$", porAntiguedad.Valor.Folio);

        // Exacto: lo mismo, pero 300.00 y 300.00 deja 200.00 en el más viejo y 0.00 en el más nuevo.
        var (e2, admin2, cliente2) = await BaseAsync();
        using var escenario2 = e2;
        var a = await e2.VentaConFolioAsync(admin2, cliente2, 500m, 1, fecha: DateTimeOffset.UtcNow.AddDays(-10));
        var b = await e2.VentaConFolioAsync(admin2, cliente2, 300m, 2);
        var exacto = await e2.AbonarAsync(admin2, cliente2, 600m, aplicaciones: [new(a.DocumentoPorCobrarId, 300m), new(b.DocumentoPorCobrarId, 300m)]);
        Assert.True(exacto.EsCorrecto, exacto.Error?.Mensaje);
        Assert.Equal(200m, await e2.SaldoAsync(a.DocumentoPorCobrarId));
        Assert.Equal(0m, await e2.SaldoAsync(b.DocumentoPorCobrarId));
        await e2.AssertSaldosIgualesALosMovimientosAsync();
        Assert.Equal(1, await e2.ContarAsync("syn_bandeja_salida", "tipo = 'fin.abono.registrado'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_FIN_03_AC_FIN_03_BR_FIN_003_600_aplicados_al_primero_y_parte_al_segundo_dejan_0_y_200()
    {
        var (e, admin, cliente) = await BaseAsync();
        using var escenario = e;
        var primero = await e.VentaConFolioAsync(admin, cliente, 500m, 1);
        var segundo = await e.VentaConFolioAsync(admin, cliente, 300m, 2);

        // El caso literal: quien abona dice a qué documentos va, 500.00 al primero y los 100.00 restantes al segundo.
        var abono = await e.AbonarAsync(admin, cliente, 600m, aplicaciones: [new(primero.DocumentoPorCobrarId, 500m), new(segundo.DocumentoPorCobrarId, 100m)]);

        Assert.True(abono.EsCorrecto, abono.Error?.Mensaje);
        Assert.Equal(600m, abono.Valor.Importe);
        Assert.Equal(0m, await e.SaldoAsync(primero.DocumentoPorCobrarId));
        Assert.Equal(200m, await e.SaldoAsync(segundo.DocumentoPorCobrarId));
        Assert.Equal(200m, abono.Valor.SaldoRestanteDelCliente);
        Assert.Equal(2, await e.ContarAsync("fin_abono_aplicacion"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_FIN_03_nunca_excede_la_deuda_y_el_excedente_es_explicito()
    {
        var (e, admin, cliente) = await BaseAsync();
        using var escenario = e;
        var doc = await e.VentaConFolioAsync(admin, cliente, 500m, 1);

        var sinDecidir = await e.AbonarAsync(admin, cliente, 700m);
        Assert.Equal("fin.abono.excede_adeudo", sinDecidir.Error!.Codigo);
        Assert.Equal(500m, Convert.ToDecimal(sinDecidir.Error.Datos!["adeudo"]));
        Assert.Equal(200m, Convert.ToDecimal(sinDecidir.Error.Datos["sobrante"]));
        Assert.Equal(500m, await e.SaldoAsync(doc.DocumentoPorCobrarId));
        Assert.Equal(0, await e.ContarAsync("fin_abono"));

        var cambioSinEfectivo = await e.AbonarAsync(admin, cliente, 700m, efectivo: 100m, excedente: ExcedenteDeAbono.Cambio);
        Assert.Equal("fin.abono.cambio_excede_efectivo", cambioSinEfectivo.Error!.Codigo);

        var cambio = await e.AbonarAsync(admin, cliente, 700m, efectivo: 700m, excedente: ExcedenteDeAbono.Cambio);
        Assert.True(cambio.EsCorrecto, cambio.Error?.Mensaje);
        Assert.Equal(200m, cambio.Valor.Cambio);
        Assert.Equal(500m, cambio.Valor.Importe);
        Assert.Null(cambio.Valor.SaldoFavor);
        Assert.Equal(0m, await e.SaldoAsync(doc.DocumentoPorCobrarId));

        // Sin documentos abiertos: sin excedente no hay adeudo; con saldo a favor, queda para la próxima venta; con cambio no tiene sentido.
        Assert.Equal("fin.abono.sin_adeudo", (await e.AbonarAsync(admin, cliente, 50m)).Error!.Codigo);
        Assert.Equal("fin.abono.sin_adeudo", (await e.AbonarAsync(admin, cliente, 50m, excedente: ExcedenteDeAbono.Cambio)).Error!.Codigo);
        var anticipo = await e.AbonarAsync(admin, cliente, 80m, excedente: ExcedenteDeAbono.SaldoFavor);
        Assert.True(anticipo.EsCorrecto, anticipo.Error?.Mensaje);
        Assert.Equal(80m, anticipo.Valor.SaldoFavor!.Importe);
        Assert.Equal(80m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_saldo_favor"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'fin.saldo_favor.movido'"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_FIN_03_los_documentos_ajenos_o_con_menos_saldo_se_rechazan_y_un_cliente_con_la_linea_cancelada_si_abona()
    {
        var (e, admin, cliente) = await BaseAsync();
        using var escenario = e;
        var otro = await e.LineaOkAsync(admin, await e.ClienteAsync(admin, "Otro cliente"), 1_000m, 5);
        var propio = await e.VentaConFolioAsync(admin, cliente, 100m, 1);
        var ajeno = await e.VentaConFolioAsync(admin, otro, 100m, 2);

        var deOtro = await e.AbonarAsync(admin, cliente, 50m, aplicaciones: [new(ajeno.DocumentoPorCobrarId, 50m)]);
        Assert.Equal("fin.abono.documento_no_es_del_cliente", deOtro.Error!.Codigo);
        var demasiado = await e.AbonarAsync(admin, cliente, 150m, aplicaciones: [new(propio.DocumentoPorCobrarId, 150m)]);
        Assert.Equal("fin.abono.excede_saldo", demasiado.Error!.Codigo);
        Assert.Equal(propio.DocumentoPorCobrarId, Guid.Parse((string)demasiado.Error.Datos!["documentoPorCobrarId"]!.ToString()!));
        Assert.Equal("core.no_existe", (await e.AbonarAsync(admin, cliente, 50m, aplicaciones: [new(Guid.CreateVersion7(), 50m)])).Error!.Codigo);
        Assert.Equal("core.datos_invalidos", (await e.AbonarAsync(admin, cliente, 0m)).Error!.Codigo);
        Assert.Equal("fin.abono.cliente_no_valido", (await e.AbonarAsync(admin, Guid.CreateVersion7().ToString(), 10m)).Error!.Codigo);

        var cancelar = await e.LineaAsync(admin, cliente, 100_000m, 30, version: 1, estado: "cancelada", motivo: "Sin crédito");
        Assert.Equal(HttpStatusCode.OK, cancelar.Estado);
        var abona = await e.AbonarAsync(admin, cliente, 40m);
        Assert.True(abona.EsCorrecto, abona.Error?.Mensaje);
        Assert.Equal(60m, await e.SaldoAsync(propio.DocumentoPorCobrarId));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_FIN_07_el_mismo_abono_dos_veces_es_409_con_el_registro_y_no_aplica_dos_veces()
    {
        var (e, admin, cliente) = await BaseAsync();
        using var escenario = e;
        var doc = await e.VentaConFolioAsync(admin, cliente, 500m, 1);
        var id = Guid.CreateVersion7();

        var primero = await e.AbonarAsync(admin, cliente, 200m, abonoId: id);
        var repetido = await e.AbonarAsync(admin, cliente, 200m, abonoId: id);

        _ = await e.AbonarAsync(admin, cliente, 50m);
        var tarde = await e.AbonarAsync(admin, cliente, 200m, abonoId: id);

        Assert.True(primero.EsCorrecto);
        Assert.Equal("fin.abono.ya_registrado", repetido.Error!.Codigo);
        Assert.Equal("fin.abono.ya_registrado", tarde.Error!.Codigo);
        var registro = Assert.IsType<AbonoRegistrado>(repetido.Error.Datos!["abono"]);
        Assert.Equal(primero.Valor.Folio, registro.Folio);
        Assert.Equal("Cliente de abonos", primero.Valor.TerceroNombre);
        Assert.Equal(primero.Valor.TerceroNombre, registro.TerceroNombre);

        // Lo MISMO que la primera vez, incluido el saldo de aquel momento (se imprime en el recibo), aunque después haya habido otro abono.
        var igual = Assert.IsType<AbonoRegistrado>(tarde.Error.Datos!["abono"]);
        Assert.Equal(primero.Valor.SaldoRestanteDelCliente, igual.SaldoRestanteDelCliente);
        Assert.Equal(300m, igual.SaldoRestanteDelCliente);
        Assert.Equal(primero.Valor.Cambio, igual.Cambio);
        Assert.Equal(primero.Valor.Importe, igual.Importe);
        Assert.Equal(primero.Valor.Aplicaciones, igual.Aplicaciones);
        Assert.Equal(300m, igual.Aplicaciones[0].SaldoDespues);
        Assert.Equal(250m, await e.SaldoAsync(doc.DocumentoPorCobrarId));
        Assert.Equal(2, await e.ContarAsync("fin_abono"));
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_FIN_01_varias_cajas_abonando_al_mismo_documento_nunca_dejan_saldo_negativo()
    {
        var (e, admin, cliente) = await BaseAsync();
        using var escenario = e;
        var doc = await e.VentaConFolioAsync(admin, cliente, 150m, 1);

        // Seis cajas abonan 100.00 al mismo tiempo, sin excedente indicado: entra 150.00 en total y el resto se rechaza.
        var resultados = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => e.AbonarAsync(admin, cliente, 100m, excedente: ExcedenteDeAbono.SaldoFavor)));

        Assert.All(resultados, r => Assert.True(r.EsCorrecto, r.Error?.Mensaje));
        Assert.Equal(0m, await e.SaldoAsync(doc.DocumentoPorCobrarId));
        Assert.Equal(450m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe) FROM fin_saldo_favor"));
        Assert.Equal(150m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(importe) FROM fin_abono_aplicacion"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_FIN_01_ventas_y_abonos_a_la_vez_del_mismo_cliente_no_se_bloquean_entre_si()
    {
        var (e, admin, cliente) = await BaseAsync(1_000_000m);
        using var escenario = e;
        for (var i = 1; i <= 4; i++)
        {
            _ = await e.VentaConFolioAsync(admin, cliente, 1_000m, i);
        }

        var tareas = new List<Task<bool>>();
        for (var i = 0; i < 10; i++)
        {
            var n = 10 + i;
            tareas.Add(Task.Run(async () => (await e.VentaConFolioAsync(admin, cliente, 100m, n)).Saldo == 100m));
            tareas.Add(Task.Run(async () => (await e.AbonarAsync(admin, cliente, 100m, excedente: ExcedenteDeAbono.SaldoFavor)).EsCorrecto));
        }

        var ok = await Task.WhenAll(tareas);

        Assert.All(ok, Assert.True);
        Assert.Equal(4_000m, await e.ConsultarEscalarAsync<decimal>("SELECT SUM(saldo) FROM fin_documento_cobrar"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }
}
