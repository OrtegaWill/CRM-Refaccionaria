using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-050 criterio 2 (SPEC-VEN-003 §5.1): dos correcciones sobre el mismo documento a la vez. Una conexión aparte retiene la fila del documento (el primer bloqueo de toda corrección);
/// las dos peticiones llegan y quedan esperando ahí, y al soltarla corren una tras otra con el traslape garantizado, sin sueños ni azar. Datos ficticios.
/// </summary>
public sealed class CorreccionesConcurrentesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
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

        Assert.Fail($"No llegaron a esperar {esperas} transacciones en la fila del documento.");
    }

    /// <summary>Lanza las dos peticiones con la fila del documento retenida, espera a que las dos estén bloqueadas y suelta.</summary>
    private static async Task<RespuestaHttp[]> TraslapadasAsync(EscenarioDeSesion e, string documento, Func<Task<RespuestaHttp>> primera, Func<Task<RespuestaHttp>> segunda)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        await using (var orden = new MySqlCommand($"SELECT id FROM ven_documento WHERE id = UUID_TO_BIN('{documento}') FOR UPDATE", conexion, transaccion))
        {
            _ = await orden.ExecuteScalarAsync();
        }

        var tareas = new[] { Task.Run(primera), Task.Run(segunda) };
        await EsperarBloqueadasAsync(e, 2);
        Assert.All(tareas, t => Assert.False(t.IsCompleted, "Una corrección terminó sin esperar la fila del documento."));
        await transaccion.CommitAsync();
        return await Task.WhenAll(tareas).WaitAsync(TimeSpan.FromSeconds(90));
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_2_dos_devoluciones_a_la_vez_de_la_misma_linea_solo_dejan_pasar_una_y_la_pieza_regresa_una_sola_vez()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = m.E;
        var p = await m.E.ProductoAsync(m.T, "CON-1", 20m, existencia: 20m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente concurrente");
        var doc = await m.VenderAsync([new(p, 4m)], cliente);
        await m.CobrarAsync(doc, await m.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{doc}')"));
        var linea = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var existenciaVendida = await m.E.ExistenciaAsync(p, m.T.Almacen);
        var version = await m.VersionAsync(doc);

        // Cada una con su identificador y su autorización ya aprobada: lo único que las separa es el orden en el que entran.
        // Contenidos distintos (3 y 2 de las 4 vendidas): la misma huella reutilizaría la autorización ya aprobada de la otra.
        object[] tres = [EscenarioCorrecciones.Linea(linea, 3m)];
        object[] dosPiezas = [EscenarioCorrecciones.Linea(linea, 2m)];
        var uno = EscenarioVentas.NuevoId();
        var dos = EscenarioVentas.NuevoId();
        var autorizacionUno = await m.AprobarSolicitudAsync(await m.DevolverAsync(doc, version, tres, "saldoFavor", uno));
        var autorizacionDos = await m.AprobarSolicitudAsync(await m.DevolverAsync(doc, version, dosPiezas, "saldoFavor", dos));

        var r = await TraslapadasAsync(
            m.E, doc,
            () => m.DevolverAsync(doc, version, tres, "saldoFavor", uno, [autorizacionUno]),
            () => m.DevolverAsync(doc, version, dosPiezas, "saldoFavor", dos, [autorizacionDos]));

        Assert.Equal(1, r.Count(x => x.Estado == HttpStatusCode.Created));
        var perdedora = r.Single(x => x.Estado != HttpStatusCode.Created);
        Assert.Contains(((int)perdedora.Estado, perdedora.Codigo), new (int, string?)[] { (409, "core.version_obsoleta"), (422, "BR-VEN-013") });
        Assert.Equal(1, await m.E.ContarAsync("ven_devolucion"));
        var devuelta = await m.E.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(cantidad), 0) FROM ven_devolucion_linea");
        Assert.Contains(devuelta, new[] { 2m, 3m });
        Assert.Equal(existenciaVendida + devuelta, await m.E.ExistenciaAsync(p, m.T.Almacen));
        Assert.Equal(1, await m.E.ContarAsync("inv_movimiento", "tipo = 'entrada_devolucion_cliente'"));
        Assert.Equal(await m.E.ConsultarEscalarAsync<decimal>("SELECT importe FROM ven_devolucion"), await m.SaldoFavorAsync(cliente));
        await EscenarioInventarios.AssertSaldosIgualesALosMovimientosAsync(m.E);
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_2_cancelar_y_devolver_a_la_vez_solo_dejan_pasar_una_y_nunca_queda_la_venta_cancelada_con_devolucion()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = m.E;
        var p = await m.E.ProductoAsync(m.T, "CON-2", 20m, existencia: 20m);
        var doc = await m.VenderAsync([new(p, 4m)]);
        var linea = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var existenciaVendida = await m.E.ExistenciaAsync(p, m.T.Almacen);
        var version = await m.VersionAsync(doc);

        object[] dos = [EscenarioCorrecciones.Linea(linea, 2m)];
        var cancelacionId = EscenarioVentas.NuevoId();
        var devolucionId = EscenarioVentas.NuevoId();
        var autorizacionCancelar = await m.AprobarSolicitudAsync(await m.CancelarAsync(doc, version, cancelacionId));
        var autorizacionDevolver = await m.AprobarSolicitudAsync(await m.DevolverAsync(doc, version, dos, "reembolso", devolucionId));

        var r = await TraslapadasAsync(
            m.E, doc,
            () => m.CancelarAsync(doc, version, cancelacionId, autorizacionCancelar),
            () => m.DevolverAsync(doc, version, dos, "reembolso", devolucionId, [autorizacionDevolver]));

        Assert.True(r.Count(x => x.Estado is HttpStatusCode.OK or HttpStatusCode.Created) == 1, string.Join(" | ", r.Select(x => x.Texto)));
        var cancelaciones = await m.E.ContarAsync("ven_cancelacion");
        var devoluciones = await m.E.ContarAsync("ven_devolucion");
        Assert.Equal(1, cancelaciones + devoluciones);

        // Lo que regresó al almacén es lo cancelado completo o lo devuelto, nunca las dos cosas.
        var regresado = await m.E.ExistenciaAsync(p, m.T.Almacen) - existenciaVendida;
        Assert.Equal(cancelaciones == 1 ? 4m : 2m, regresado);
        await EscenarioInventarios.AssertSaldosIgualesALosMovimientosAsync(m.E);
    }

    /// <summary>Como <see cref="TraslapadasAsync"/>, pero retiene una fila cualquiera (SQL dado) y deja que cada operación guarde su resultado.</summary>
    private static async Task TraslapeSobreAsync(EscenarioDeSesion e, string filaParaRetener, params Func<Task>[] operaciones)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        await using (var orden = new MySqlCommand(filaParaRetener, conexion, transaccion))
        {
            _ = await orden.ExecuteScalarAsync();
        }

        var tareas = operaciones.Select(o => Task.Run(o)).ToArray();
        await EsperarBloqueadasAsync(e, operaciones.Length);
        Assert.All(tareas, t => Assert.False(t.IsCompleted, "Una operación terminó sin esperar la fila retenida."));
        await transaccion.CommitAsync();
        await Task.WhenAll(tareas).WaitAsync(TimeSpan.FromSeconds(90));
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_2_devolver_y_cobrar_a_la_vez_el_mismo_documento_cuadran_al_centavo_gane_quien_gane()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = m.E;
        var p = await m.E.ProductoAsync(m.T, "CON-4", 37.45m, existencia: 20m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente cobro y devolucion");
        var doc = await m.VenderAsync([new(p, 4m)], cliente);
        var total = await m.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{doc}')");
        var linea = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var version = await m.VersionAsync(doc);
        object[] dos = [EscenarioCorrecciones.Linea(linea, 2m)];
        var devolucionId = EscenarioVentas.NuevoId();
        var autorizacion = await m.AprobarSolicitudAsync(await m.DevolverAsync(doc, version, dos, "saldoFavor", devolucionId));

        RespuestaHttp? devuelta = null;
        Resultado<PagoAplicado>? cobro = null;
        await TraslapeSobreAsync(
            m.E, $"SELECT id FROM ven_documento WHERE id = UUID_TO_BIN('{doc}') FOR UPDATE",
            async () => devuelta = await m.DevolverAsync(doc, version, dos, "saldoFavor", devolucionId, [autorizacion]),
            async () => cobro = await m.E.EnProcesoAsync(m.Cajero, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(Guid.Parse(doc), Guid.CreateVersion7(), total, CancellationToken.None)));

        Assert.DoesNotContain((int)devuelta!.Estado, new[] { 500, 502, 503 });
        var cobrado = cobro!.EsCorrecto ? total : 0m;
        var aSaldoPendiente = await m.E.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(importe_saldo_pendiente), 0) FROM ven_devolucion");
        var devueltoTotal = await m.E.ConsultarEscalarAsync<decimal>("SELECT COALESCE(SUM(importe), 0) FROM ven_devolucion");
        var saldoDocumento = await m.E.ConsultarEscalarAsync<decimal>($"SELECT saldo_por_pagar FROM ven_documento WHERE id = UUID_TO_BIN('{doc}')");
        // Lo que se debía, menos lo cobrado y lo que la devolución bajó del adeudo: el saldo del documento, nunca negativo; el resto de lo devuelto es del cliente.
        Assert.True(saldoDocumento >= 0m, saldoDocumento.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(total - cobrado - aSaldoPendiente, saldoDocumento);
        Assert.Equal(devueltoTotal - aSaldoPendiente, await m.SaldoFavorAsync(cliente));
        Assert.Equal(devuelta.Estado == HttpStatusCode.Created ? 1 : 0, await m.E.ContarAsync("ven_devolucion"));
        await EscenarioInventarios.AssertSaldosIgualesALosMovimientosAsync(m.E);
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_2_devolver_y_abonar_a_la_vez_el_mismo_credito_cuadran_el_saldo_del_documento_y_el_del_cliente()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var marco = m.E;
        var p = await m.E.ProductoAsync(m.T, "CON-5", 100m, existencia: 50m, costo: 41.37m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente abono y devolucion");
        _ = await m.E.LineaOkAsync(m.AdminFin, cliente, 5000m, 30);
        await m.E.SerieDeAbonosAsync(m.T.Admin);
        var doc = await m.VenderAsync([new(p, 10m)], cliente, aCredito: true);
        var linea = (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;
        var version = await m.VersionAsync(doc);
        var porCobrar = await m.PorCobrarAsync(doc);
        var inicial = await m.SaldoFinAsync(doc);
        var abono = 300m;
        object[] ochoPiezas = [EscenarioCorrecciones.Linea(linea, 8m)];
        var devolucionId = EscenarioVentas.NuevoId();
        var autorizacion = await m.AprobarSolicitudAsync(await m.DevolverAsync(doc, version, ochoPiezas, "saldoFavor", devolucionId));

        RespuestaHttp? devuelta = null;
        Resultado<AbonoRegistrado>? abonado = null;
        await TraslapeSobreAsync(
            m.E, $"SELECT id FROM fin_documento_cobrar WHERE id = UUID_TO_BIN('{porCobrar}') FOR UPDATE",
            async () => devuelta = await m.DevolverAsync(doc, version, ochoPiezas, "saldoFavor", devolucionId, [autorizacion]),
            async () => abonado = await m.E.AbonarAsync(m.AdminFin, cliente, abono, aplicaciones: [new AplicacionDeAbonoSolicitada(porCobrar, abono)]));

        Assert.Equal(HttpStatusCode.Created, devuelta!.Estado);
        var abonoAplicado = abonado!.EsCorrecto ? abono : 0m;
        var devuelto = await m.E.ConsultarEscalarAsync<decimal>("SELECT importe FROM ven_devolucion");
        var saldo = await m.SaldoFinAsync(doc);
        var favor = await m.SaldoFavorAsync(cliente);
        // Se debía el inicial: lo abonado y lo devuelto lo bajan, sin pasar de cero; lo devuelto de más (ya pagado por el cliente) es saldo a favor.
        Assert.Equal(Math.Max(0m, inicial - abonoAplicado - devuelto), saldo);
        Assert.Equal(Math.Max(0m, abonoAplicado + devuelto - inicial), favor);
        Assert.True(saldo >= 0m && favor >= 0m);
    }
}
