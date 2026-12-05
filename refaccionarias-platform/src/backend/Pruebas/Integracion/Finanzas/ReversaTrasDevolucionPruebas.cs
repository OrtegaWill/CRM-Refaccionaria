using Microsoft.Extensions.DependencyInjection;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// IT-355 (H-45 A, DEC-219; BR-FIN-003 y BR-FIN-004): un abono que una devolución ya convirtió en saldo a favor no se revierte; si no, el cliente queda debiendo
/// mercancía que regresó y además conserva el saldo a favor. Venta, abono y devolución reales. Datos ficticios.
/// </summary>
public sealed class ReversaTrasDevolucionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Caso(MundoDeCorrecciones M, string Cliente, string Documento, Guid Abono, string Supervisor, string Motivo);

    /// <summary>Venta a crédito de 500 (5 piezas de 100) con un abono, y después la devolución de <paramref name="piezas"/> con saldo a favor.</summary>
    private async Task<Caso> PrepararAsync(decimal abono, decimal piezas)
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var producto = await m.E.ProductoAsync(m.T, "REV-1", 100m, existencia: 50m, costo: 40m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente ficticio de la reversa");
        _ = await m.E.LineaOkAsync(m.AdminFin, cliente, 5000m, 30);
        await m.E.SerieDeAbonosAsync(m.T.Admin);
        var supervisor = await m.E.UsuarioFinAsync("autorizareversa", PermisosDeFinanzas.AbonoAutorizarReversa);
        var motivo = await m.E.MotivoDeReversaAsync(m.AdminFin);
        var documento = await m.VenderAsync([new(producto, 5m)], cliente, aCredito: true);
        var abonoId = Guid.CreateVersion7();
        var abonado = await m.E.AbonarAsync(m.AdminFin, cliente, abono, aplicaciones: [new AplicacionDeAbonoSolicitada(await m.PorCobrarAsync(documento), abono)], abonoId: abonoId);
        Assert.True(abonado.EsCorrecto, abonado.Error?.Codigo);
        var linea = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{documento}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var devuelta = await m.DevolverAutorizadaAsync(documento, [EscenarioCorrecciones.Linea(linea, piezas)], "saldoFavor");
        Assert.True(devuelta.Estado == System.Net.HttpStatusCode.Created, devuelta.Texto);
        return new Caso(m, cliente, documento, abonoId, supervisor, motivo);
    }

    private static async Task AssertReversaRechazadaSinCambiosAsync(Caso c, decimal deuda, decimal favor)
    {
        var r = await c.M.E.ReversaAutorizadaAsync(c.M.AdminFin, c.Supervisor, c.Abono, c.Motivo);
        Assert.False(r.EsCorrecto, $"La reversa pasó: deuda {await c.M.SaldoFinAsync(c.Documento)} y saldo a favor {await c.M.SaldoFavorAsync(c.Cliente)}.");
        Assert.Equal(deuda, await c.M.SaldoFinAsync(c.Documento));
        Assert.Equal(favor, await c.M.SaldoFavorAsync(c.Cliente));
        Assert.Equal("vigente", await c.M.E.ConsultarEscalarAsync<string>("SELECT estado FROM fin_abono"));
    }

    [Theory(Timeout = 240_000)]
    [InlineData(500, 500)]
    [InlineData(300, 300)]
    public async Task BR_FIN_003_no_se_revierte_un_abono_que_una_devolucion_convirtio_entero_o_en_parte_en_saldo_a_favor(int abono, int favor)
    {
        var c = await PrepararAsync(abono, 5m);
        using var e = c.M.E;
        await AssertReversaRechazadaSinCambiosAsync(c, 0m, favor);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_FIN_003_tampoco_se_revierte_si_ese_saldo_a_favor_ya_se_gasto()
    {
        var c = await PrepararAsync(500m, 5m);
        using var e = c.M.E;
        var gastado = await c.M.E.ComoAsync(c.M.AdminFin, s => s.GetRequiredService<ISaldosFavor>().AplicarAsync(Guid.Parse(c.Cliente), new OrigenDeOperacion("ven.documento", Guid.CreateVersion7()), 500m, CancellationToken.None));
        Assert.True(gastado.EsCorrecto, gastado.Error?.Codigo);
        await AssertReversaRechazadaSinCambiosAsync(c, 0m, 0m);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_FIN_003_si_la_devolucion_solo_bajo_el_adeudo_el_abono_si_se_revierte()
    {
        // Abono de 100 y devolución de 300: cabe en los 400 que se debían; nada pasa a saldo a favor.
        var c = await PrepararAsync(100m, 3m);
        using var e = c.M.E;
        var r = await c.M.E.ReversaAutorizadaAsync(c.M.AdminFin, c.Supervisor, c.Abono, c.Motivo);
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        Assert.Equal(200m, await c.M.SaldoFinAsync(c.Documento));
        Assert.Equal(0m, await c.M.SaldoFavorAsync(c.Cliente));
    }
}
