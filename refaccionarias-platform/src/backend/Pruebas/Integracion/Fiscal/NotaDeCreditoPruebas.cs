using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.NotasDeCredito;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 13, BR-FIS-003: nota de crédito (egreso) por devolución contra el simulador. CP-FIS-53, CP-FIS-71 y la mutación 1 (única <c>devolucion_activa</c>), con
/// concurrencia. Estados, papeles, tipos y parámetros escritos aquí (L4). La venta es de tres piezas cobradas; cada devolución, de una.
/// </summary>
public sealed class NotaDeCreditoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Mundo(MundoDeTimbrado M, MundoDeCorrecciones C) : IDisposable
    {
        public EscenarioDeSesion E => M.E;

        public void Dispose() => M.Dispose();
    }

    private async Task<Mundo> MundoAsync(bool conF13 = true, Action<IServiceCollection>? mas = null)
    {
        var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, mas);
        var e = m.E;
        var cajero = await EscenarioCatalogo.UsuarioAsync(e, "cajero", [.. EscenarioVentas.Todos, "ven.devolucion.registrar"]);
        var gerente = await EscenarioCatalogo.UsuarioAsync(e, "gerente", ["ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo"]);
        var adminFin = await e.UsuarioFinAsync("adminfin");
        await e.SerieAsync(m.T.Admin, "ven.devolucion");
        var serie = await e.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "fis.egreso", prefijo = "S1H-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        var devolver = EscenarioVentas.NuevoId();
        await e.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{devolver}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DEVOL', 'Motivo DEVOL', 'devolucionVenta', 1, UTC_TIMESTAMP(3))");
        if (conF13)
        {
            await ConfigurarF13Async(m);
        }

        return new Mundo(m, new MundoDeCorrecciones(e, m.T, cajero, gerente, adminFin, EscenarioVentas.NuevoId(), devolver));
    }

    private static async Task ConfigurarF13Async(MundoDeTimbrado m)
    {
        await m.E.ParametroAsync(m.T.Admin, "fis.egreso_tipo_relacion", "empresa", "01");
        await m.E.ParametroAsync(m.T.Admin, "fis.egreso_uso_cfdi", "empresa", "G03");
        await m.E.ParametroAsync(m.T.Admin, "fis.egreso_forma_pago", "empresa", "factura");
    }

    /// <summary>Vende tres piezas al cliente con datos fiscales y las cobra; devuelve el documento.</summary>
    private static async Task<string> VentaDeTresAsync(Mundo w)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await w.E.CalcularYVenderAsync(w.M.T.Admin, id, [new(w.M.Producto, 3m)], w.M.Cliente);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var total = await w.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{id}')");
        await w.C.CobrarAsync(id, total);
        return id;
    }

    private static async Task<Guid> FacturarYTimbrarAsync(Mundo w, string documento)
    {
        var id = Guid.CreateVersion7();
        var r = await w.M.FacturarAsync(documento, id);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(id));
        return id;
    }

    private static async Task<string> DevolverUnaAsync(Mundo w, string documento)
    {
        var linea = await w.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{documento}')");
        var id = EscenarioVentas.NuevoId();
        var r = await w.C.DevolverAutorizadaAsync(documento, [EscenarioCorrecciones.Linea(linea, 1m)], devolucionId: id);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    private static Task<VueltaDeNotasDeCredito> EmitirAsync(Mundo w, bool completa = false) =>
        w.E.EnOperacionAsync(s => s.GetRequiredService<EmisionDeNotasDeCredito>().EmitirPendientesAsync(completa, CancellationToken.None));

    private static Task<long> EgresosAsync(Mundo w, string condicion = "1 = 1") =>
        w.E.ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM fis_comprobante WHERE tipo = 'egreso' AND {condicion}");

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_53_la_devolucion_de_una_venta_facturada_crea_un_egreso_relacionado_con_la_factura_y_se_timbra()
    {
        using var w = await MundoAsync();
        var documento = await VentaDeTresAsync(w);
        var factura = await FacturarYTimbrarAsync(w, documento);
        var uuid = await w.M.UuidAsync(factura);
        var devolucion = await DevolverUnaAsync(w, documento);

        var vuelta = await EmitirAsync(w);

        Assert.Equal(1, vuelta.Emitidas);
        var egreso = Guid.Parse(await w.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fis_comprobante WHERE tipo = 'egreso'"));
        Assert.Equal("pendiente", await w.M.EstadoAsync(egreso));
        Assert.Equal("pendiente", await w.M.ColaAsync(egreso));
        var importe = await w.E.ConsultarEscalarAsync<decimal>($"SELECT importe FROM ven_devolucion WHERE id = UUID_TO_BIN('{devolucion}')");
        Assert.True(importe > 0m);
        Assert.Equal(importe, await w.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM fis_comprobante WHERE id = UUID_TO_BIN('{egreso}')"));
        Assert.Equal(
            $"corrige|{documento}|{devolucion}|1",
            await w.E.ConsultarEscalarAsync<string>(
                $"SELECT CONCAT(papel, '|', BIN_TO_UUID(documento_venta_id), '|', BIN_TO_UUID(devolucion_id), '|', activo) FROM fis_comprobante_documento WHERE comprobante_id = UUID_TO_BIN('{egreso}')"));
        Assert.Equal(
            $"{factura}|{uuid}|01",
            await w.E.ConsultarEscalarAsync<string>(
                $"SELECT CONCAT(BIN_TO_UUID(relacionado_id), '|', uuid_relacionado, '|', tipo_relacion) FROM fis_comprobante_relacion WHERE comprobante_id = UUID_TO_BIN('{egreso}')"));
        Assert.Equal(
            $"{MundoDeTimbrado.RfcDelReceptor}|G03|01|PUE|S1H-",
            await w.E.ConsultarEscalarAsync<string>($"SELECT CONCAT(receptor_rfc, '|', uso_cfdi, '|', forma_pago, '|', metodo_pago, '|', serie) FROM fis_comprobante WHERE id = UUID_TO_BIN('{egreso}')"));
        Assert.Equal(1, await w.E.ContarAsync("ven_devolucion", $"id = UUID_TO_BIN('{devolucion}')"));
        Assert.Equal(1, await w.E.ContarAsync("fis_bitacora", $"comprobante_id = UUID_TO_BIN('{egreso}') AND operacion = 'solicitar'"));
        Assert.Equal(1, await w.E.ContarAsync("core_bitacora", $"entidad = 'fis_comprobante' AND entidad_id = UUID_TO_BIN('{egreso}') AND accion = 'solicitar'"));
        Assert.Equal(1, await w.E.ContarAsync("syn_bandeja_salida", "tipo = 'fis.comprobante.registrado' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.tipo')) = 'egreso' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.documentos[0].papel')) = 'corrige'"));

        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(egreso));
        var xml = Encoding.UTF8.GetString(await w.E.ConsultarEscalarAsync<byte[]>(
            $"SELECT contenido FROM fis_comprobante_xml WHERE comprobante_id = UUID_TO_BIN('{egreso}') AND tipo = 'timbrado'"));
        Assert.Contains("TipoDeComprobante=\"E\"", xml, StringComparison.Ordinal);
        Assert.Contains("TipoRelacion=\"01\"", xml, StringComparison.Ordinal);
        Assert.Contains($"UUID=\"{uuid}\"", xml, StringComparison.OrdinalIgnoreCase);

        // La consulta del comprobante lo muestra con su relación (punto 6).
        var detalle = await w.E.ObtenerAsync($"/api/v1/fis/comprobantes/{egreso}", w.M.F.Admin);
        Assert.True(detalle.Estado == HttpStatusCode.OK, detalle.Texto);
        Assert.Equal("egreso", detalle.Cuerpo.GetProperty("tipo").GetString());
        Assert.Equal(uuid, detalle.Cuerpo.GetProperty("relacionados")[0].GetProperty("uuid").GetString(), StringComparer.OrdinalIgnoreCase);

        // El historial del cliente la muestra como nota de crédito junto a la factura (SPEC-TER-001).
        var quien = await EscenarioFiscal.UsuarioAsync(w.E, "ficha", "ter.tercero.consultar", "fis.comprobante.consultar");
        var historial = await w.E.ObtenerAsync($"/api/v1/ter/terceros/{w.M.Cliente}/historial?modulo=fis", quien);
        Assert.True(historial.Estado == HttpStatusCode.OK, historial.Texto);
        var elementos = historial.Cuerpo.GetProperty("secciones")[0].GetProperty("elementos").EnumerateArray()
            .Select(x => (x.GetProperty("id").GetGuid(), x.GetProperty("tipo").GetString())).ToList();
        Assert.Equal(2, elementos.Count);
        Assert.Contains((egreso, "nota_credito"), elementos);
        Assert.Contains((factura, "factura"), elementos);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_71_tres_devoluciones_hasta_agotar_la_venta_dan_tres_egresos_que_suman_el_total_y_la_tarea_dos_veces_no_duplica()
    {
        using var w = await MundoAsync();
        var documento = await VentaDeTresAsync(w);
        _ = await FacturarYTimbrarAsync(w, documento);
        for (var i = 0; i < 3; i++)
        {
            _ = await DevolverUnaAsync(w, documento);
        }

        Assert.Equal(3, (await EmitirAsync(w)).Emitidas);
        Assert.Equal(0, (await EmitirAsync(w)).Revisadas);

        Assert.Equal(3, await EgresosAsync(w));
        var total = await w.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{documento}')");
        Assert.Equal(total, await w.E.ConsultarEscalarAsync<decimal>("SELECT SUM(total) FROM fis_comprobante WHERE tipo = 'egreso'"));
        Assert.Equal(3, await w.E.ConsultarEscalarAsync<long>("SELECT siguiente - 1 FROM core_serie_folio WHERE tipo_documento = 'fis.egreso'"));
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal(3, await EgresosAsync(w, "estado = 'timbrado'"));

        // Revisión diaria: lo devuelto y los egresos cuadran.
        Assert.Equal("sin diferencias", await w.E.EnOperacionAsync(s => s.GetRequiredService<EmisionDeNotasDeCredito>().RevisarDiferenciasAsync(CancellationToken.None)));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIS_003_la_tarea_en_ocho_vueltas_simultaneas_crea_un_solo_egreso_por_devolucion_y_un_folio_por_egreso()
    {
        using var w = await MundoAsync();
        var documento = await VentaDeTresAsync(w);
        _ = await FacturarYTimbrarAsync(w, documento);
        for (var i = 0; i < 3; i++)
        {
            _ = await DevolverUnaAsync(w, documento);
        }

        var vueltas = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => EmitirAsync(w)));

        Assert.Equal(3, vueltas.Sum(v => v.Emitidas));
        Assert.Equal(3, await EgresosAsync(w));
        Assert.Equal(3, await w.E.ContarAsync("fis_comprobante_documento", "papel = 'corrige'"));
        Assert.Equal(3, await w.E.ContarAsync("fis_cola", "estado = 'pendiente'"));
        Assert.Equal(3, await w.E.ConsultarEscalarAsync<long>("SELECT siguiente - 1 FROM core_serie_folio WHERE tipo_documento = 'fis.egreso'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIS_003_con_la_factura_sin_timbrar_el_egreso_espera_y_nace_al_timbrarse_igual_que_una_devolucion_anterior_a_la_factura()
    {
        using var w = await MundoAsync();

        // Factura en cola: la devolución no tiene egreso todavía.
        var documento = await VentaDeTresAsync(w);
        var factura = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await w.M.FacturarAsync(documento, factura)).Estado);
        _ = await DevolverUnaAsync(w, documento);
        var antes = await w.E.ContarAsync("fis_bitacora");
        var vuelta = await EmitirAsync(w);
        Assert.Equal(1, vuelta.EnEspera);
        Assert.Equal(0, await EgresosAsync(w));
        Assert.Equal(antes, await w.E.ContarAsync("fis_bitacora"));

        // Devolución anterior a la factura (F6) y más de 24 horas después: la arrastra la factura recién timbrada.
        var otro = await VentaDeTresAsync(w);
        _ = await DevolverUnaAsync(w, otro);
        w.E.Reloj.Avanzar(TimeSpan.FromHours(30));
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        var segunda = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await w.M.FacturarAsync(otro, segunda)).Estado);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(factura));
        Assert.Equal("timbrado", await w.M.EstadoAsync(segunda));

        Assert.Equal(2, (await EmitirAsync(w)).Emitidas);
        Assert.Equal(1, await w.E.ContarAsync("fis_comprobante_relacion", $"relacionado_id = UUID_TO_BIN('{factura}')"));
        Assert.Equal(1, await w.E.ContarAsync("fis_comprobante_relacion", $"relacionado_id = UUID_TO_BIN('{segunda}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIS_003_sin_los_valores_del_contador_F13_no_se_emite_ningun_egreso_y_la_revision_diaria_lo_deja_como_diferencia()
    {
        using var w = await MundoAsync(conF13: false);
        var documento = await VentaDeTresAsync(w);
        _ = await FacturarYTimbrarAsync(w, documento);
        _ = await DevolverUnaAsync(w, documento);
        var antes = await w.E.ContarAsync("fis_bitacora");

        Assert.Equal(0, (await EmitirAsync(w)).Revisadas);

        Assert.Equal(0, await EgresosAsync(w));
        Assert.Equal(antes, await w.E.ContarAsync("fis_bitacora"));
        var folio = await w.E.ConsultarEscalarAsync<string>($"SELECT folio FROM ven_documento WHERE id = UUID_TO_BIN('{documento}')");
        var revision = await w.E.EnOperacionAsync(s => s.GetRequiredService<EmisionDeNotasDeCredito>().RevisarDiferenciasAsync(CancellationToken.None));
        Assert.StartsWith(folio + " devuelto ", revision, StringComparison.Ordinal);
        Assert.EndsWith(" egresos 0.00", revision, StringComparison.Ordinal);

        // Con F13 configurado, la siguiente vuelta lo emite.
        await ConfigurarF13Async(w.M);
        Assert.Equal(1, (await EmitirAsync(w)).Emitidas);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIS_003_una_devolucion_que_espero_mas_de_un_dia_sigue_siendo_candidata_y_sale_en_la_vuelta_completa()
    {
        using var w = await MundoAsync(conF13: false);
        var documento = await VentaDeTresAsync(w);
        _ = await FacturarYTimbrarAsync(w, documento);
        _ = await DevolverUnaAsync(w, documento);
        Assert.Equal(0, (await EmitirAsync(w)).Emitidas);

        w.E.Reloj.Avanzar(TimeSpan.FromHours(25));
        await ConfigurarF13Async(w.M);

        // La vuelta de cada minuto ya no la ve (más de 24 horas); la completa, sí.
        Assert.Equal(0, (await EmitirAsync(w)).Emitidas);
        Assert.Equal(1, (await EmitirAsync(w, completa: true)).Emitidas);
        Assert.Equal(0, (await EmitirAsync(w, completa: true)).Revisadas);
        Assert.Equal(1, await EgresosAsync(w));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIS_003_la_devolucion_que_excede_el_total_amparado_no_crea_egreso_y_la_revision_diaria_la_deja_como_diferencia()
    {
        using var w = await MundoAsync();
        var documento = await VentaDeTresAsync(w);
        _ = await FacturarYTimbrarAsync(w, documento);
        _ = await DevolverUnaAsync(w, documento);
        Assert.Equal(1, (await EmitirAsync(w)).Emitidas);

        // Datos preparados: el total amparado queda un centavo debajo de dos piezas (VEN no deja devolver más de lo vendido).
        await w.E.EjecutarAsync($"UPDATE fis_comprobante_documento SET total = 231.99 WHERE ampara_activo = UUID_TO_BIN('{documento}')");
        _ = await DevolverUnaAsync(w, documento);

        var vuelta = await EmitirAsync(w);

        Assert.Equal(0, vuelta.Emitidas);
        Assert.Equal(1, vuelta.EnEspera);
        Assert.Equal(1, await EgresosAsync(w));
        Assert.Equal(116.00m, await w.E.ConsultarEscalarAsync<decimal>("SELECT SUM(total) FROM fis_comprobante WHERE tipo = 'egreso'"));
        Assert.Equal(1, await w.E.ConsultarEscalarAsync<long>("SELECT siguiente - 1 FROM core_serie_folio WHERE tipo_documento = 'fis.egreso'"));
        var folio = await w.E.ConsultarEscalarAsync<string>($"SELECT folio FROM ven_documento WHERE id = UUID_TO_BIN('{documento}')");
        Assert.Equal(
            folio + " devuelto 232.00 egresos 116.00",
            await w.E.EnOperacionAsync(s => s.GetRequiredService<EmisionDeNotasDeCredito>().RevisarDiferenciasAsync(CancellationToken.None)));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIS_003_la_devolucion_de_una_venta_en_la_global_da_un_egreso_al_publico_en_general_relacionado_con_la_global()
    {
        using var w = await MundoAsync(mas: s => s.AddSingleton<Plataforma.Ventas.Contratos.IPagosRecibidosDeDocumento, PagosEnEfectivo>());
        var serie = await w.E.PublicarAsync("/api/v1/core/series", w.M.T.Admin, new { tipoDocumento = "fis.global", prefijo = "S1G-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await w.E.ParametroAsync(w.M.T.Admin, "fis.global_periodicidad", "empresa", "diaria");
        var quien = await EscenarioFiscal.UsuarioAsync(w.E, "global", "fis.global.emitir", "fis.comprobante.consultar");
        var documento = await VentaDeTresAsync(w);
        var total = await w.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM ven_documento WHERE id = UUID_TO_BIN('{documento}')");
        w.E.Reloj.Avanzar(TimeSpan.FromDays(1));
        var global = Guid.CreateVersion7();
        var r = await w.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/fis/globales", quien, new { globalId = global, desde = "2026-11-30", hasta = "2026-11-30", totalEsperado = total, documentosEsperados = 1 }, Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(global));
        var uuid = await w.M.UuidAsync(global);
        var devolucion = await DevolverUnaAsync(w, documento);

        Assert.Equal(1, (await EmitirAsync(w)).Emitidas);

        var egreso = Guid.Parse(await w.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fis_comprobante WHERE tipo = 'egreso'"));
        Assert.Equal(
            "XAXX010101000|PUBLICO EN GENERAL|616|S01|01",
            await w.E.ConsultarEscalarAsync<string>(
                $"SELECT CONCAT(receptor_rfc, '|', receptor_nombre, '|', receptor_regimen, '|', uso_cfdi, '|', forma_pago) FROM fis_comprobante WHERE id = UUID_TO_BIN('{egreso}')"));
        Assert.Equal($"{uuid}|01", await w.E.ConsultarEscalarAsync<string>($"SELECT CONCAT(uuid_relacionado, '|', tipo_relacion) FROM fis_comprobante_relacion WHERE comprobante_id = UUID_TO_BIN('{egreso}')"));
        Assert.Equal(
            await w.E.ConsultarEscalarAsync<decimal>($"SELECT importe FROM ven_devolucion WHERE id = UUID_TO_BIN('{devolucion}')"),
            await w.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM fis_comprobante WHERE id = UUID_TO_BIN('{egreso}')"));
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(egreso));
    }
}
