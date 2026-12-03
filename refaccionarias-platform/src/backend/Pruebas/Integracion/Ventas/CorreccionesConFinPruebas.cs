using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-050 parte 3, criterio 8 (SPEC-VEN-003 §5.1): una falla de FIN no deja nada, y con FIN deshabilitado para la empresa se vende de contado y se devuelve con reembolso, pero no hay crédito ni saldo a favor.
/// Los literales de códigos y rutas son propios (L4). Datos ficticios.
/// </summary>
public sealed class CorreccionesConFinPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<MundoDeCorrecciones> MundoAsync() => EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static async Task<string> LineaDeAsync(MundoDeCorrecciones m, string doc) =>
        (await m.E.ObtenerAsync($"/api/v1/ven/documentos/{doc}", m.Cajero)).Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString()!;

    [Fact(Timeout = 240_000)]
    public async Task Criterio_8_si_FIN_falla_al_bajar_el_adeudo_no_queda_ni_salida_ni_devolucion_ni_folio_y_la_autorizacion_sigue_sirviendo()
    {
        var m = await MundoAsync();
        using var marco = m.E;
        var p = await m.E.ProductoAsync(m.T, "FIN-1", 100m, existencia: 50m, costo: 41.37m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente de falla de FIN");
        _ = await m.E.LineaOkAsync(m.AdminFin, cliente, 5000m, 30);
        var doc = await m.VenderAsync([new(p, 10m)], cliente, aCredito: true);
        var linea = await LineaDeAsync(m, doc);
        var version = await m.VersionAsync(doc);
        var existencia = await m.E.ExistenciaAsync(p, m.T.Almacen);
        var saldo = await m.SaldoFinAsync(doc);
        object[] dos = [EscenarioCorrecciones.Linea(linea, 2m)];
        var id = EscenarioVentas.NuevoId();
        var autorizacion = await m.AprobarSolicitudAsync(await m.DevolverAsync(doc, version, dos, "saldoFavor", id));
        var serie = await m.E.ConsultarEscalarAsync<string>("SELECT CAST(siguiente AS CHAR) FROM core_serie_folio WHERE tipo_documento = 'ven.devolucion'");

        // FIN rechaza cualquier cambio al documento por cobrar: lo que VEN e INV ya hicieron en la transacción se revierte completo.
        await m.E.EjecutarAsync("CREATE TRIGGER falla_fin_prueba BEFORE UPDATE ON fin_documento_cobrar FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Falla simulada de FIN'");
        var fallida = await m.DevolverAsync(doc, version, dos, "saldoFavor", id, [autorizacion]);
        await m.E.EjecutarAsync("DROP TRIGGER falla_fin_prueba");

        Assert.True((int)fallida.Estado >= 500, fallida.Texto);
        Assert.Equal(0, await m.E.ContarAsync("ven_devolucion"));
        Assert.Equal(0, await m.E.ContarAsync("ven_devolucion_linea"));
        Assert.Equal(0, await m.E.ContarAsync("inv_movimiento", "tipo = 'entrada_devolucion_cliente'"));
        Assert.Equal(0, await m.E.ContarAsync("ven_documento_linea", "cantidad_devuelta > 0"));
        Assert.Equal(existencia, await m.E.ExistenciaAsync(p, m.T.Almacen));
        Assert.Equal(saldo, await m.SaldoFinAsync(doc));
        Assert.Equal(0m, await m.SaldoFavorAsync(cliente));
        Assert.Equal(0, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'ven.devolucion.registrada'"));
        Assert.Equal(serie, await m.E.ConsultarEscalarAsync<string>("SELECT CAST(siguiente AS CHAR) FROM core_serie_folio WHERE tipo_documento = 'ven.devolucion'"));
        Assert.Equal(1, await m.E.ContarAsync("core_autorizacion", $"id = UUID_TO_BIN('{autorizacion}') AND estado = 'aprobada'"));
        await EscenarioInventarios.AssertSaldosIgualesALosMovimientosAsync(m.E);

        // Repuesta FIN, la misma devolución y la misma autorización proceden.
        var buena = await m.DevolverAsync(doc, version, dos, "saldoFavor", id, [autorizacion]);
        Assert.True(buena.Estado == HttpStatusCode.Created, buena.Texto);
        Assert.Equal(saldo - 200m, await m.SaldoFinAsync(doc));
    }

    [Fact(Timeout = 240_000)]
    public async Task Criterio_8_con_FIN_deshabilitado_no_hay_credito_ni_saldo_a_favor_y_una_venta_de_contado_se_devuelve_con_reembolso()
    {
        var m = await MundoAsync();
        using var marco = m.E;
        var p = await m.E.ProductoAsync(m.T, "FIN-2", 100m, existencia: 50m, costo: 41.37m);
        var cliente = await m.E.ClienteAsync(m.T, "Cliente sin FIN");
        var contado = await m.VenderAsync([new(p, 4m)], cliente);
        var linea = await LineaDeAsync(m, contado);

        await m.E.EjecutarAsync(
            $"INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en) VALUES (UUID_TO_BIN('{EscenarioVentas.NuevoId()}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'fin', 0, UTC_TIMESTAMP(3)) "
            + "ON DUPLICATE KEY UPDATE habilitado = 0");

        var credito = await m.E.CalcularYVenderAsync(m.Cajero, EscenarioVentas.NuevoId(), [new(p, 1m)], cliente, aCredito: true);
        Assert.Equal("ven.credito.modulo_no_disponible", credito.Codigo);
        Assert.Equal(1, await m.E.ContarAsync("ven_documento"));

        var aFavor = await m.DevolverAutorizadaAsync(contado, [EscenarioCorrecciones.Linea(linea, 1m)], "saldoFavor");
        Assert.Equal("ven.saldo_favor.modulo_no_disponible", aFavor.Codigo);
        Assert.Equal(0, await m.E.ContarAsync("ven_devolucion"));

        var existencia = await m.E.ExistenciaAsync(p, m.T.Almacen);
        var reembolso = await m.DevolverAutorizadaAsync(contado, [EscenarioCorrecciones.Linea(linea, 1m)], "reembolso");
        Assert.True(reembolso.Estado == HttpStatusCode.Created, reembolso.Texto);
        Assert.Equal(existencia + 1m, await m.E.ExistenciaAsync(p, m.T.Almacen));
        Assert.Equal(1, await m.E.ContarAsync("ven_devolucion"));
    }
}
