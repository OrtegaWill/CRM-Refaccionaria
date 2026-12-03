using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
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
}
