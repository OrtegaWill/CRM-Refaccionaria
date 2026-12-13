using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Fiscal.Aplicacion.Globales;
using Plataforma.Fiscal.Aplicacion.Impresion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>Lo que POS diría de cómo se cobró cada venta: todo en la forma <c>EFECTIVO</c>, que la prueba corresponde con la clave 01.</summary>
internal sealed class PagosEnEfectivo : IPagosRecibidosDeDocumento
{
    public Task<IReadOnlyList<PagoRecibidoDeDocumento>> PorDocumentosAsync(Guid empresaId, Guid sucursalId, IReadOnlyCollection<Guid> documentoIds, CancellationToken cancelacion) =>
        Task.FromResult<IReadOnlyList<PagoRecibidoDeDocumento>>([.. documentoIds.Select(d => new PagoRecibidoDeDocumento(d, "EFECTIVO", 1m))]);
}

/// <summary>
/// SPEC-FIS-001 §6.1 punto 12 contra la base: CP-FIS-69, CP-FIS-70 y las mutaciones de §18 punto 12 (venta en cola, de otra sucursal, día UTC). Rutas, códigos e importes escritos aquí (L4).
/// El reloj de la prueba arranca el 2026-11-30 12:00 UTC; las ventas son de 116.00.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class FacturaGlobalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Globales = "/api/v1/fis/globales";
    private const string Dia = "2026-11-30";
    private const string Propuesta = $"{Globales}/propuesta?desde={Dia}&hasta={Dia}";

    private async Task<(MundoDeTimbrado M, string Quien)> MundoAsync(bool conPeriodicidad = true)
    {
        var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, s => s.AddSingleton<IPagosRecibidosDeDocumento, PagosEnEfectivo>());
        var serie = await m.E.PublicarAsync("/api/v1/core/series", m.T.Admin, new { tipoDocumento = "fis.global", prefijo = "S1G-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        if (conPeriodicidad)
        {
            await m.E.ParametroAsync(m.T.Admin, "fis.global_periodicidad", "empresa", "diaria");
        }

        return (m, await EscenarioFiscal.UsuarioAsync(m.E, "global", "fis.global.emitir", "fis.comprobante.consultar"));
    }

    private static Task<RespuestaHttp> EmitirAsync(MundoDeTimbrado m, string quien, Guid id, decimal total, int documentos, string? clave = null) =>
        m.E.ConClaveAsync(HttpMethod.Post, Globales, quien, new { globalId = id, desde = Dia, hasta = Dia, totalEsperado = total, documentosEsperados = documentos }, clave ?? Guid.NewGuid().ToString());

    private static Dictionary<string, string> Excluidos(JsonElement propuesta) =>
        propuesta.GetProperty("excluidos").EnumerateArray().ToDictionary(e => e.GetProperty("documentoId").GetString()!, e => e.GetProperty("motivo").GetString()!, StringComparer.OrdinalIgnoreCase);

    private static Task<long> FolioGlobalAsync(MundoDeTimbrado m) =>
        m.E.ConsultarEscalarAsync<long>("SELECT siguiente FROM core_serie_folio WHERE tipo_documento = 'fis.global'");

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_70_incluidas_mas_excluidas_son_las_ventas_de_la_sucursal_y_ni_la_venta_en_cola_ni_la_de_otra_sucursal_entran()
    {
        var (m, quien) = await MundoAsync();
        using var _ = m;
        var a = await m.VentaCobradaAsync();
        var b = await m.VentaCobradaAsync();
        var enCola = await m.VentaCobradaAsync();
        var individual = await m.FacturarAsync(enCola);
        Assert.True(individual.Estado == HttpStatusCode.Created, individual.Texto);
        var cancelada = await m.VentaCobradaAsync();
        await m.E.EjecutarAsync($"UPDATE ven_documento SET estado = 'cancelado' WHERE id = UUID_TO_BIN('{cancelada}')");
        var ajena = await m.VentaCobradaAsync();
        await m.E.EjecutarAsync($"UPDATE ven_documento SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{ajena}')");

        var p = await m.E.ObtenerAsync(Propuesta, quien);

        Assert.True(p.Estado == HttpStatusCode.OK, p.Texto);
        Assert.Equal(2, p.Cuerpo.GetProperty("documentos").GetInt32());
        Assert.Equal(232.00m, p.Cuerpo.GetProperty("total").GetDecimal());
        Assert.False(p.Cuerpo.GetProperty("cerrado").GetBoolean());
        var excluidos = Excluidos(p.Cuerpo);
        Assert.Equal(2, excluidos.Count);
        Assert.Equal("fis.global.con_comprobante", excluidos[enCola]);
        Assert.Contains(cancelada, excluidos.Keys, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(ajena, p.Texto, StringComparison.OrdinalIgnoreCase);

        var sin = await m.E.ObtenerAsync($"/api/v1/fis/documentos-sin-comprobante?desde={Dia}&hasta={Dia}", quien);
        Assert.True(sin.Estado == HttpStatusCode.OK, sin.Texto);
        Assert.Equal(
            new[] { a, b }.Order(StringComparer.OrdinalIgnoreCase),
            sin.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("documentoId").GetString()!).Order(StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);

        var sinPermiso = await EscenarioFiscal.UsuarioAsync(m.E, "solo-consulta", "fis.comprobante.consultar");
        Assert.Equal(HttpStatusCode.Forbidden, (await m.E.ObtenerAsync(Propuesta, sinPermiso)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await EmitirAsync(m, sinPermiso, Guid.CreateVersion7(), 232.00m, 2)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto_12_el_dia_es_el_de_la_zona_de_la_sucursal_y_el_periodo_abierto_es_422_sin_gastar_folio()
    {
        var (m, quien) = await MundoAsync();
        using var _ = m;
        await m.VentaCobradaAsync();

        // 2026-12-01 03:00 UTC: en UTC ya es diciembre, en la sucursal (Ciudad de México) todavía es 30 de noviembre.
        m.E.Reloj.Avanzar(TimeSpan.FromHours(15));
        Assert.False((await m.E.ObtenerAsync(Propuesta, quien)).Cuerpo.GetProperty("cerrado").GetBoolean());
        var abierta = await EmitirAsync(m, quien, Guid.CreateVersion7(), 116.00m, 1);
        Assert.True(abierta.Estado == HttpStatusCode.UnprocessableEntity, abierta.Texto);
        Assert.Equal("fis.global.periodo_abierto", abierta.Codigo);
        Assert.Equal(0, await m.E.ContarAsync("fis_comprobante"));
        Assert.Equal(1, await FolioGlobalAsync(m));

        m.E.Reloj.Avanzar(TimeSpan.FromHours(4));
        Assert.True((await m.E.ObtenerAsync(Propuesta, quien)).Cuerpo.GetProperty("cerrado").GetBoolean());
        var distinta = await EmitirAsync(m, quien, Guid.CreateVersion7(), 115.99m, 1);
        Assert.True(distinta.Estado == HttpStatusCode.Conflict, distinta.Texto);
        Assert.Equal("fis.global.propuesta_desactualizada", distinta.Codigo);
        Assert.Equal(0, await m.E.ContarAsync("fis_comprobante"));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_70_el_dia_es_el_de_la_zona_de_la_sucursal_tambien_en_el_cambio_de_horario()
    {
        var (m, _) = await MundoAsync();
        using var mundo = m;

        // America/Tijuana deja el horario de verano el 2027-11-07: ese dia empieza a las 07:00 UTC (-7) y termina a las 08:00 UTC del 8 (-8).
        await m.E.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = 'America/Tijuana' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        await m.E.EjecutarAsync("UPDATE fis_sucursal SET zona_horaria = 'America/Tijuana'");
        const string DelCambio = $"{Globales}/propuesta?desde=2027-11-07&hasta=2027-11-07";

        // 07:30 UTC del 8 es 23:30 del 7; con el desfase de verano ya seria el 8.
        m.E.Reloj.Ahora = new DateTimeOffset(2027, 11, 8, 7, 30, 0, TimeSpan.Zero);
        // Las sesiones del arranque ya vencieron: entran de nuevo quien vende y quien emite.
        var vendedor = await EscenarioCatalogo.UsuarioAsync(m.E, "admin-tarde", EscenarioVentas.Todos);
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "global-tarde", "fis.global.emitir", "fis.comprobante.consultar");
        var delDia = await m.VentaCobradaAsync(vendedor: vendedor);
        m.E.Reloj.Ahora = new DateTimeOffset(2027, 11, 8, 7, 59, 59, TimeSpan.Zero);
        var antes = await m.E.ObtenerAsync(DelCambio, quien);
        Assert.True(antes.Estado == HttpStatusCode.OK, antes.Texto);
        Assert.False(antes.Cuerpo.GetProperty("cerrado").GetBoolean());

        m.E.Reloj.Ahora = new DateTimeOffset(2027, 11, 8, 8, 30, 0, TimeSpan.Zero);
        var delSiguiente = await m.VentaCobradaAsync(vendedor: vendedor);
        var p = await m.E.ObtenerAsync(DelCambio, quien);

        Assert.True(p.Estado == HttpStatusCode.OK, p.Texto);
        Assert.True(p.Cuerpo.GetProperty("cerrado").GetBoolean());
        Assert.Equal(1, p.Cuerpo.GetProperty("documentos").GetInt32());
        Assert.Equal(116.00m, p.Cuerpo.GetProperty("total").GetDecimal());
        Assert.Empty(Excluidos(p.Cuerpo));
        Assert.DoesNotContain(delSiguiente, p.Texto, StringComparison.OrdinalIgnoreCase);

        var r = await m.E.ConClaveAsync(
            HttpMethod.Post, Globales, quien, new { globalId = Guid.CreateVersion7(), desde = "2027-11-07", hasta = "2027-11-07", totalEsperado = 116.00m, documentosEsperados = 1 }, Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_documento", $"documento_venta_id = UUID_TO_BIN('{delDia}') AND activo = 1"));
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_documento"));
        Assert.Equal(new DateTime(2027, 11, 8, 0, 30, 0, DateTimeKind.Unspecified), await m.E.ConsultarEscalarAsync<DateTime>("SELECT fecha FROM fis_comprobante"));
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto_12_avisa_antes_de_las_24_horas_del_cierre_deja_de_avisar_al_emitir_y_la_venta_tardia_dice_su_causa()
    {
        var (m, _) = await MundoAsync();
        using var mundo = m;
        await m.VentaCobradaAsync();
        async Task<List<JsonElement>> AvisosAsync(string usuario)
        {
            var r = await m.E.ObtenerAsync("/api/v1/fis/preparacion", usuario);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            return [.. r.Cuerpo.GetProperty("avisos").EnumerateArray()];
        }

        // El 30 de noviembre cierra en la Ciudad de Mexico a las 06:00 UTC del 1 de diciembre; a las 17:59 UTC aun no pasan 12 horas.
        m.E.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 17, 59, 0, TimeSpan.Zero);
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "global-aviso", "fis.global.emitir", "fis.comprobante.consultar");
        Assert.Empty(await AvisosAsync(quien));

        m.E.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);
        var aviso = Assert.Single(await AvisosAsync(quien));
        Assert.Equal("fis.global.plazo_por_vencer", aviso.GetProperty("codigo").GetString());
        Assert.Equal(Dia, aviso.GetProperty("desde").GetString());
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 6, 0, 0, TimeSpan.Zero), aviso.GetProperty("limite").GetDateTimeOffset());
        Assert.Equal(1, aviso.GetProperty("documentos").GetInt32());
        Assert.Equal(116.00m, aviso.GetProperty("total").GetDecimal());

        await using (var alcance = m.E.Servicios.CreateAsyncScope())
        {
            var detalle = await alcance.ServiceProvider.GetRequiredService<AvisosDeGlobal>().RevisarAsync(CancellationToken.None);
            Assert.Contains("fis.global.plazo_por_vencer 2026-11-30 1", detalle, StringComparison.Ordinal);
        }

        m.E.Reloj.Ahora = new DateTimeOffset(2026, 12, 2, 6, 0, 0, TimeSpan.Zero);
        quien = await EscenarioFiscal.UsuarioAsync(m.E, "global-vencida", "fis.global.emitir", "fis.comprobante.consultar");
        Assert.Equal("fis.global.plazo_vencido", Assert.Single(await AvisosAsync(quien)).GetProperty("codigo").GetString());

        var emitida = await EmitirAsync(m, quien, Guid.CreateVersion7(), 116.00m, 1);
        Assert.True(emitida.Estado == HttpStatusCode.Created, emitida.Texto);
        Assert.Empty(await AvisosAsync(quien));

        // Venta que llega tarde al periodo ya emitido.
        var vendedor = await EscenarioCatalogo.UsuarioAsync(m.E, "admin-aviso", EscenarioVentas.Todos);
        var tardia = await m.VentaCobradaAsync(vendedor: vendedor);
        await m.E.EjecutarAsync($"UPDATE ven_documento SET fecha_local = '{Dia}' WHERE id = UUID_TO_BIN('{tardia}')");
        var otra = await EmitirAsync(m, quien, Guid.CreateVersion7(), 116.00m, 1);
        Assert.True(otra.Estado == HttpStatusCode.UnprocessableEntity, otra.Texto);
        Assert.Equal("fis.global.periodo_ya_emitido", otra.Codigo);
        Assert.Empty(await AvisosAsync(quien));
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto_12_sin_periodicidad_no_hay_global()
    {
        var (m, quien) = await MundoAsync(conPeriodicidad: false);
        using var _ = m;
        await m.VentaCobradaAsync();
        m.E.Reloj.Avanzar(TimeSpan.FromDays(1));

        var p = await m.E.ObtenerAsync(Propuesta, quien);
        var r = await EmitirAsync(m, quien, Guid.CreateVersion7(), 116.00m, 1);

        Assert.True(p.Estado == HttpStatusCode.UnprocessableEntity, p.Texto);
        Assert.Equal("fis.global.sin_periodicidad", p.Codigo);
        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
        Assert.Equal("fis.global.sin_periodicidad", r.Codigo);
        Assert.Equal(0, await m.E.ContarAsync("fis_comprobante"));
    }

    [Fact(Timeout = 300_000)]
    public async Task T8_se_emite_por_partes_con_el_folio_de_cada_venta_se_timbra_y_repetir_no_crea_otra()
    {
        var (m, quien) = await MundoAsync();
        using var _ = m;
        await m.E.ParametroAsync(m.T.Admin, "fis.global_maximo_documentos", "empresa", 2);
        for (var i = 0; i < 3; i++)
        {
            await m.VentaCobradaAsync();
        }

        m.E.Reloj.Avanzar(TimeSpan.FromDays(1));
        var id = Guid.CreateVersion7();
        var clave = Guid.NewGuid().ToString();

        var r = await EmitirAsync(m, quien, id, 348.00m, 3, clave);

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(2, r.Cuerpo.GetProperty("partes").GetArrayLength());
        Assert.Equal(2, await m.E.ContarAsync("fis_comprobante", "tipo = 'global'"));
        Assert.Equal(2, await m.E.ContarAsync("fis_cola"));
        Assert.Equal(348.00m, await m.E.ConsultarEscalarAsync<decimal>("SELECT SUM(total) FROM fis_comprobante"));
        Assert.Equal(3, await m.E.ConsultarEscalarAsync<long>(
            "SELECT COUNT(*) FROM fis_comprobante_documento c JOIN ven_documento v ON v.id = c.documento_venta_id AND v.folio = c.documento_folio WHERE c.activo = 1"));

        var mismaClave = await EmitirAsync(m, quien, id, 348.00m, 3, clave);
        Assert.True(mismaClave.Estado == HttpStatusCode.Created, mismaClave.Texto);
        var mismoId = await EmitirAsync(m, quien, id, 348.00m, 3);
        Assert.True(mismoId.Estado == HttpStatusCode.OK, mismoId.Texto);
        Assert.True(mismoId.Cuerpo.GetProperty("yaExistia").GetBoolean());
        Assert.Equal(2, mismoId.Cuerpo.GetProperty("partes").GetArrayLength());
        var otra = await EmitirAsync(m, quien, Guid.CreateVersion7(), 348.00m, 3);
        Assert.True(otra.Estado == HttpStatusCode.UnprocessableEntity, otra.Texto);
        Assert.Equal("fis.global.sin_documentos", otra.Codigo);
        Assert.Equal(2, await m.E.ContarAsync("fis_comprobante"));
        Assert.Equal(3, await FolioGlobalAsync(m));

        await m.ProcesarAsync();
        Assert.Equal(2, await m.E.ContarAsync("fis_comprobante", "estado = 'timbrado'"));
        Assert.Equal(2, (await m.E.ObtenerAsync(Globales, quien)).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_69_global_e_individual_a_la_vez_sobre_la_misma_venta_solo_una_la_ampara()
    {
        var (m, quien) = await MundoAsync();
        using var _ = m;
        var ventas = new List<string>();
        for (var i = 0; i < 6; i++)
        {
            ventas.Add(await m.VentaCobradaAsync());
        }

        m.E.Reloj.Avanzar(TimeSpan.FromDays(1));
        var disputada = ventas[0];
        var version = await m.VersionAsync(disputada);

        var global = EmitirAsync(m, quien, Guid.CreateVersion7(), 696.00m, 6);
        var individual = m.FacturarAsync(disputada, version: version);
        await Task.WhenAll(global, individual);
        var (g, i2) = (await global, await individual);

        Assert.True((g.Estado == HttpStatusCode.Created) ^ (i2.Estado == HttpStatusCode.Created), g.Texto + " | " + i2.Texto);
        var perdedora = g.Estado == HttpStatusCode.Created ? i2 : g;
        Assert.True(perdedora.Estado == HttpStatusCode.Conflict, perdedora.Texto);
        Assert.Equal(g.Estado == HttpStatusCode.Created ? "BR-FIS-002" : "fis.global.propuesta_desactualizada", perdedora.Codigo);
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_documento", $"documento_venta_id = UUID_TO_BIN('{disputada}') AND activo = 1"));

        // La que pierde no deja nada a medias: un comprobante, una entrada de cola y sin folio global gastado.
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante"));
        Assert.Equal(1, await m.E.ContarAsync("fis_cola"));
        Assert.Equal(g.Estado == HttpStatusCode.Created ? 2 : 1, await FolioGlobalAsync(m));
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto_12_una_venta_sin_impuestos_entra_con_el_objeto_de_su_concepto_y_sin_objeto_se_excluye()
    {
        var (m, quien) = await MundoAsync();
        using var _ = m;
        var conObjeto = await m.E.ProductoAsync(m.T, "SIN-1", 50m, existencia: 5m, conIva: false);
        var sinObjeto = await m.E.ProductoAsync(m.T, "SIN-2", 70m, existencia: 5m, conIva: false);
        await m.E.EjecutarAsync(
            "INSERT INTO fis_clave_concepto (id, empresa_id, alcance, concepto_id, clave_producto, clave_unidad, objeto_impuesto, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'concepto', UUID_TO_BIN('{conObjeto}'), '01010101', 'H87', '01', UTC_TIMESTAMP(3))");
        await m.VentaCobradaAsync(conObjeto);
        var fuera = await m.VentaCobradaAsync(sinObjeto);
        m.E.Reloj.Avanzar(TimeSpan.FromDays(1));

        var p = await m.E.ObtenerAsync(Propuesta, quien);

        Assert.True(p.Estado == HttpStatusCode.OK, p.Texto);
        Assert.Equal(1, p.Cuerpo.GetProperty("documentos").GetInt32());
        Assert.Equal(50.00m, p.Cuerpo.GetProperty("total").GetDecimal());
        Assert.Equal("BR-FIS-005", Assert.Single(Excluidos(p.Cuerpo), x => string.Equals(x.Key, fuera, StringComparison.OrdinalIgnoreCase)).Value);
        var r = await EmitirAsync(m, quien, Guid.CreateVersion7(), 50.00m, 1);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal("01", await m.E.ConsultarEscalarAsync<string>("SELECT objeto_impuesto FROM fis_comprobante_concepto"));
        await m.ProcesarAsync();
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante", "estado = 'timbrado'"));
    }

    /// <summary>Copia por SQL una venta ya cobrada, con sus líneas e impuestos, <paramref name="copias"/> veces: venderlas una por una no es lo que se mide.</summary>
    private static async Task ClonarVentaAsync(MundoDeTimbrado m, string venta, int copias)
    {
        static string Nuevo(string columna) => $"UNHEX(MD5(CONCAT(HEX(t.{columna}), '-', serie.n)))";
        var origen = $"t.documento_id = UUID_TO_BIN('{venta}')";
        var tablas = new (string Tabla, string Filtro, Dictionary<string, string> Cambios)[]
        {
            ("ven_documento", $"t.id = UUID_TO_BIN('{venta}')", new() { ["id"] = Nuevo("id"), ["folio"] = "CONCAT(t.folio, '-', serie.n)", ["folio_numero"] = "t.folio_numero + serie.n" }),
            ("ven_documento_linea", origen, new() { ["id"] = Nuevo("id"), ["documento_id"] = Nuevo("documento_id") }),
            ("ven_documento_linea_impuesto", $"t.linea_id IN (SELECT id FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{venta}'))", new() { ["id"] = Nuevo("id"), ["linea_id"] = Nuevo("linea_id") }),
        };
        foreach (var (tabla, filtro, cambios) in tablas)
        {
            var columnas = (await m.E.ConsultarEscalarAsync<string>(
                "SELECT GROUP_CONCAT(column_name ORDER BY ordinal_position) FROM information_schema.columns "
                + $"WHERE table_schema = DATABASE() AND table_name = '{tabla}' AND extra NOT LIKE '%VIRTUAL%' AND extra NOT LIKE '%STORED%'")).Split(',');
            await m.E.EjecutarAsync(
                $"INSERT INTO {tabla} ({string.Join(", ", columnas)}) "
                + $"WITH RECURSIVE serie (n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM serie WHERE n < {copias}) "
                + $"SELECT {string.Join(", ", columnas.Select(c => cambios.GetValueOrDefault(c, "t." + c)))} FROM {tabla} t CROSS JOIN serie WHERE {filtro}");
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_FIS_81_la_global_de_1000_ventas_se_arma_y_sella_en_10_segundos_o_menos()
    {
        var (m, quien) = await MundoAsync();
        using var _ = m;
        await ClonarVentaAsync(m, await m.VentaCobradaAsync(), 999);
        m.E.Reloj.Avanzar(TimeSpan.FromDays(1));

        var reloj = Stopwatch.StartNew();
        var p = await m.E.ObtenerAsync(Propuesta, quien);
        var propuesta = reloj.Elapsed;
        Assert.True(p.Estado == HttpStatusCode.OK, p.Texto);
        Assert.Equal(1000, p.Cuerpo.GetProperty("documentos").GetInt32());

        reloj.Restart();
        var r = await EmitirAsync(m, quien, Guid.CreateVersion7(), 116_000.00m, 1000);
        var emision = reloj.Elapsed;

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Console.WriteLine($"CP-FIS-81: propuesta {propuesta.TotalSeconds:F2} s, emision {emision.TotalSeconds:F2} s");
        Assert.True(emision <= TimeSpan.FromSeconds(10), $"La global de 1,000 ventas tardo {emision.TotalSeconds:F2} s.");
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante", "tipo = 'global'"));
        Assert.Equal(1000, await m.E.ContarAsync("fis_comprobante_documento"));
        Assert.Equal(1000, await m.E.ContarAsync("fis_comprobante_concepto"));
        Assert.Equal(1000, await m.E.ContarAsync("fis_comprobante_impuesto"));
        Assert.Equal(116_000.00m, await m.E.ConsultarEscalarAsync<decimal>("SELECT SUM(importe) + (SELECT SUM(importe) FROM fis_comprobante_impuesto) FROM fis_comprobante_concepto"));
        Assert.Equal(1000, await m.E.ConsultarEscalarAsync<long>(
            "SELECT COUNT(*) FROM fis_comprobante_impuesto i JOIN fis_comprobante_concepto k ON k.id = i.concepto_id "
            + "JOIN fis_comprobante_documento d ON d.comprobante_id = k.comprobante_id AND d.documento_venta_id = k.documento_id WHERE k.importe = i.base"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_090_el_pdf_conserva_caracteres_especiales_y_el_de_otra_empresa_no_existe()
    {
        var (m, quien) = await MundoAsync();
        using var _ = m;
        const string Nombre = "PEÑA & HIJOS <ÁÉÍÓÚ> \"Ü\"";
        await m.E.EjecutarAsync($"UPDATE fis_receptor SET nombre = '{Nombre}'");
        var id = await m.ComprobanteAsync();
        await m.ProcesarAsync();
        Assert.Equal("timbrado", await m.EstadoAsync(id));

        var r = await m.E.ObtenerAsync($"/api/v1/fis/comprobantes/{id}/pdf", quien);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var datos = await m.E.EnOperacionAsync(s => s.GetRequiredService<ImprimirComprobante>()
            .DatosAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, id, CancellationToken.None));
        Assert.Contains(GeneradorDePdfDeComprobante.Textos(datos.Valor), t => t.Contains(Nombre, StringComparison.Ordinal));

        foreach (var tabla in new[] { "fis_comprobante", "fis_comprobante_documento", "fis_comprobante_xml", "fis_cola" })
        {
            await m.E.EjecutarAsync($"UPDATE {tabla} SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')");
        }

        var ajeno = await m.E.ObtenerAsync($"/api/v1/fis/comprobantes/{id}/pdf", quien);
        Assert.Equal(HttpStatusCode.NotFound, ajeno.Estado);
        Assert.Equal("core.no_existe", ajeno.Codigo);
    }
}
