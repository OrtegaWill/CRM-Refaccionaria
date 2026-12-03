using System.Net;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-050 parte 3: ventas a crédito con abonos, documentos vencidos y catálogo desactivado después de vender (SPEC-VEN-003 §5.1, decisiones 1 y 3 de IT-050). Datos ficticios.
/// </summary>
public sealed class CorreccionesConAbonosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<MundoDeCorrecciones> MundoAsync() => EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private sealed class Duenio(MundoDeCorrecciones m) : IDisposable
    {
        public MundoDeCorrecciones M { get; } = m;

        public void Dispose() => M.E.Dispose();
    }

    private static async Task<string> LineaDeAsync(MundoDeCorrecciones m, string doc) =>
        (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;

    private static async Task<(string Cliente, string Producto, string Doc)> VentaAbonadaAsync(MundoDeCorrecciones m, string codigo, decimal abono, bool conSerie = true)
    {
        var p = await m.E.ProductoAsync(m.T, codigo, 100m, existencia: 50m, costo: 40m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente " + codigo);
        _ = await m.E.LineaOkAsync(m.AdminFin, cliente, 5000m, 30);
        if (conSerie)
        {
            await m.E.SerieDeAbonosAsync(m.T.Admin);
        }

        var doc = await m.VenderAsync([new(p, 10m)], cliente, aCredito: true);
        var abonado = await m.E.AbonarAsync(m.AdminFin, cliente, abono, aplicaciones: [new AplicacionDeAbonoSolicitada(await m.PorCobrarAsync(doc), abono)]);
        Assert.True(abonado.EsCorrecto, abonado.Error?.Codigo);
        return (cliente, p, doc);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_VEN003_una_venta_a_credito_ya_abonada_no_se_reembolsa_en_dinero_se_resuelve_como_saldo_a_favor()
    {
        using var d = new Duenio(await MundoAsync());
        var m = d.M;
        var (cliente, p, doc) = await VentaAbonadaAsync(m, "ABO-1", 600m);
        var l = await LineaDeAsync(m, doc);
        var v = await m.VersionAsync(doc);

        // 700 devueltos: 400 bajan el adeudo y los 300 que se pagaron con abonos no pueden salir de caja: el error lo explica, con ese importe, y no se guarda nada.
        var r = await m.DevolverAsync(doc, v, [EscenarioCorrecciones.Linea(l, 7m)], "reembolso");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.devolucion.abonos_a_saldo_favor"), (r.Estado, r.Codigo));
        Assert.Equal(300m, r.Cuerpo.GetProperty("importeDeAbonos").GetDecimal());
        Assert.Contains("saldo a favor", r.Texto, StringComparison.Ordinal);
        Assert.Equal(0, await m.E.ContarAsync("ven_devolucion"));
        Assert.Equal(400m, await m.SaldoFinAsync(doc));
        Assert.Equal(0m, await m.SaldoFavorAsync(cliente));
        Assert.Equal(40m, await m.E.ExistenciaAsync(p, m.T.Almacen));

        // Lo que sí se devuelve como saldo a favor pasa igual.
        var ok = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(l, 7m)], "saldoFavor");
        Assert.True(ok.Estado == HttpStatusCode.Created, ok.Texto);
        Assert.Equal(300m, await m.SaldoFavorAsync(cliente));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_VEN003_una_devolucion_que_solo_baja_el_adeudo_se_hace_con_reembolso_aunque_haya_abonos_y_cancelar_regresa_los_abonos_como_saldo_a_favor()
    {
        using var d = new Duenio(await MundoAsync());
        var m = d.M;
        var (cliente, p, doc) = await VentaAbonadaAsync(m, "ABO-2", 600m);
        var l = await LineaDeAsync(m, doc);

        // 3 piezas (300) caben en lo que aún se debe (400): nada que reembolsar, la resolución es indiferente y el adeudo baja a 100.
        var uno = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(l, 3m)], "reembolso");
        Assert.True(uno.Estado == HttpStatusCode.Created, uno.Texto);
        Assert.Equal(100m, await m.SaldoFinAsync(doc));

        // Un abono después de la primera devolución, y otra devolución: baja el adeudo restante y solo el resto va a saldo a favor.
        var segundo = await m.E.AbonarAsync(m.AdminFin, cliente, 40m, aplicaciones: [new AplicacionDeAbonoSolicitada(await m.PorCobrarAsync(doc), 40m)]);
        Assert.True(segundo.EsCorrecto, segundo.Error?.Codigo);
        Assert.Equal(60m, await m.SaldoFinAsync(doc));
        var dos = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(l, 4m)], "saldoFavor");
        Assert.True(dos.Estado == HttpStatusCode.Created, dos.Texto);
        Assert.Equal(0m, await m.SaldoFinAsync(doc));
        Assert.Equal(340m, await m.SaldoFavorAsync(cliente));

        // Cancelar una venta a crédito con abonos: los abonos quedan como saldo a favor y el inventario regresa completo.
        var (cliente2, p2, doc2) = await VentaAbonadaAsync(m, "ABO-3", 250m, conSerie: false);
        var antes = await m.E.ExistenciaAsync(p2, m.T.Almacen);
        var cancelada = await m.CancelarAutorizadaAsync(doc2);
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);
        Assert.Equal(antes + 10m, await m.E.ExistenciaAsync(p2, m.T.Almacen));
        Assert.Equal(250m, await m.SaldoFavorAsync(cliente2));
        Assert.Equal(0m, await m.SaldoFinAsync(doc2));
        _ = p;
        await EscenarioInventarios.AssertSaldosIgualesALosMovimientosAsync(m.E);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_VEN003_un_documento_vencido_se_devuelve_igual_y_con_el_producto_o_el_almacen_desactivados_despues_de_vender_la_pieza_vuelve()
    {
        using var d = new Duenio(await MundoAsync());
        var m = d.M;
        var (cliente, p, doc) = await VentaAbonadaAsync(m, "VEN-1", 100m);
        var l = await LineaDeAsync(m, doc);

        var v = await m.VersionAsync(doc);
        var otro = await m.E.AlmacenAsync(m.T.Admin, "OTRO-ACT");

        // Pasan 45 días (plazo de 30): el documento de FIN está vencido; la devolución baja el adeudo igual.
        m.E.Reloj.Avanzar(TimeSpan.FromDays(45));
        await m.E.EjecutarAsync($"UPDATE cat_concepto SET estado = 'inactivo' WHERE id = UUID_TO_BIN('{p}')");
        await m.E.EjecutarAsync($"UPDATE inv_almacen SET activo = 0 WHERE id = UUID_TO_BIN('{m.T.Almacen}')");
        var r = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(l, 2m, "noReingresa")], "saldoFavor", version: v);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(700m, await m.SaldoFinAsync(doc));

        // Con el almacén de salida desactivado, la devolución pide otro en la línea y no deja nada (BR-VEN-013).
        var antes = await m.E.ContarAsync("ven_devolucion");
        var sinAlmacen = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(l, 1m)], "saldoFavor", version: v + 1);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ven.almacen.no_definido"), (sinAlmacen.Estado, sinAlmacen.Codigo));
        Assert.Contains("ya no está activo", sinAlmacen.Texto);
        Assert.Equal(antes, await m.E.ContarAsync("ven_devolucion"));
        Assert.Equal(700m, await m.SaldoFinAsync(doc));
        Assert.Equal(0m, await m.SaldoFavorAsync(cliente));
    }

    // Pendiente de coordinador: ContratosEnProceso.CompensarAsync de INV bloquea también el almacén original (inactivo) y responde core.no_existe aunque el destino sea otro activo.
    [Fact(Timeout = 240_000, Skip = "Requiere que INV bloquee solo el almacén de destino al compensar hacia otro (ContratosEnProceso.cs, fuera de la reserva)")]
    public async Task AC_VEN003_con_el_almacen_de_salida_desactivado_la_devolucion_procede_si_la_linea_indica_otro_almacen_activo()
    {
        using var d = new Duenio(await MundoAsync());
        var m = d.M;
        var (_, _, doc) = await VentaAbonadaAsync(m, "VEN-2", 100m);
        var l = await LineaDeAsync(m, doc);
        var otro = await m.E.AlmacenAsync(m.T.Admin, "OTRO-ACT");
        await m.E.EjecutarAsync($"UPDATE inv_almacen SET activo = 0 WHERE id = UUID_TO_BIN('{m.T.Almacen}')");
        var r = await m.DevolverAutorizadaAsync(doc, [EscenarioCorrecciones.Linea(l, 1m, "vendible", otro)], "saldoFavor");
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
    }
}
