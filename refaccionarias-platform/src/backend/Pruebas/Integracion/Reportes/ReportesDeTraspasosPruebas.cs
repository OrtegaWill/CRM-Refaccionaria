using System.Globalization;
using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Compras;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-475, SPEC-REP-002 §5.2, CP-REP-61, BR-REP-001, BR-CORE-001 y BR-CORE-002: los reportes de traspasos por HTTP con cifras escritas a mano (literales propios, L4). Datos ficticios sembrados por SQL en INV.
/// Ahora = 20 mar 2026 12:00 UTC; periodo de marzo. Desde la sucursal Uno (sesión): TR-1 enviado el 5 mar y cerrado el 12 (10 enviadas, 7 recibidas, 2 dañadas, 1 faltante; costo 12.34: faltante 12.34, dañado 24.68);
/// TR-2 enviado el 8 mar sin recibir (5, 12 días en tránsito); TR-0 enviado en febrero (fuera del periodo); TR-9 sale de la sucursal Dos (no se ve). Hacia Uno viene en camino 4 (6 enviadas, 1 recibida, 1 dañada) y un traspaso cerrado no cuenta.
/// </summary>
public sealed class ReportesDeTraspasosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Periodo = "desde=2026-03-01&hasta=2026-03-31";
    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid S3 = EscenarioDeSesion.SucursalDeOtraEmpresaId;

    private static string B(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string F(int mes, int dia) => $"'2026-{mes:D2}-{dia:D2} 12:00:00.000'";

    private static decimal D(JsonElement e, string p) => e.GetProperty(p).GetDecimal();

    private sealed record Mundo(MarcoDeCompras M, string ConCosto, string SinCosto, string SinPermiso)
    {
        public EscenarioDeSesion E => M.E;

        public Task<RespuestaHttp> VerAsync(string reporte, string consulta = "", string? token = null) => E.ObtenerAsync($"/api/v1/rep/{reporte}{consulta}", token ?? ConCosto);
    }

    private static async Task TraspasoAsync(Mundo w, Guid origen, Guid destino, string folio, string estado, int mesEnvio, int diaEnvio, (int Mes, int Dia)? cerrado, decimal enviada, decimal recibida, decimal danada, decimal costo)
    {
        var id = Guid.CreateVersion7();
        var usuario = await w.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario LIMIT 1");
        var almacen = Guid.Parse(w.M.Almacen);
        var cierre = cerrado is { } c ? F(c.Mes, c.Dia) : "NULL";
        await w.E.EjecutarAsync($"INSERT INTO inv_traspaso (id, empresa_id, sucursal_id, folio, almacen_origen_id, almacen_destino_id, sucursal_destino_id, estado, solicitado_por, solicitado_en, enviado_en, cerrado_en, creado_en) VALUES ({B(id)}, {B(Empresa)}, {B(origen)}, '{folio}', {B(almacen)}, NULL, {B(destino)}, '{estado}', {B(Guid.Parse(usuario))}, {F(mesEnvio, diaEnvio)}, {F(mesEnvio, diaEnvio)}, {cierre}, {F(mesEnvio, diaEnvio)})");
        await w.E.EjecutarAsync($"INSERT INTO inv_traspaso_linea (id, empresa_id, sucursal_id, traspaso_id, concepto_id, cantidad_solicitada, cantidad_enviada, cantidad_recibida, cantidad_danada, costo_envio, creado_en) VALUES ({B(Guid.CreateVersion7())}, {B(Empresa)}, {B(origen)}, {B(id)}, {B(Guid.Parse(w.M.Producto))}, {N(enviada)}, {N(enviada)}, {N(recibida)}, {N(danada)}, {N(costo)}, {F(mesEnvio, diaEnvio)})");
    }

    private static string N(decimal d) => d.ToString(CultureInfo.InvariantCulture);

    private static async Task EntranteAsync(Mundo w, Guid destino, Guid origen, string folio, string estado, decimal enviada, decimal recibida, decimal danada)
    {
        var id = Guid.CreateVersion7();
        await w.E.EjecutarAsync($"INSERT INTO inv_traspaso_entrante (id, empresa_id, sucursal_id, sucursal_origen_id, folio_origen, estado, enviado_en, recibido_en, creado_en) VALUES ({B(id)}, {B(Empresa)}, {B(destino)}, {B(origen)}, '{folio}', '{estado}', {F(3, 9)}, {F(3, 9)}, {F(3, 9)})");
        await w.E.EjecutarAsync($"INSERT INTO inv_traspaso_entrante_linea (id, empresa_id, sucursal_id, traspaso_entrante_id, concepto_id, cantidad_enviada, costo_envio, cantidad_recibida, cantidad_danada, creado_en) VALUES ({B(Guid.CreateVersion7())}, {B(Empresa)}, {B(destino)}, {B(id)}, {B(Guid.Parse(w.M.Producto))}, {N(enviada)}, 12.34, {N(recibida)}, {N(danada)}, {F(3, 9)})");
    }

    private async Task<Mundo> MundoAsync()
    {
        var m = await MarcoDeCompras.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        e.Reloj.Ahora = new DateTimeOffset(2026, 3, 20, 12, 0, 0, TimeSpan.Zero);
        var w = new Mundo(
            m,
            await EscenarioCatalogo.UsuarioAsync(e, "trasp-costo", "rep.inventario.consultar", "cat.costo.consultar"),
            await EscenarioCatalogo.UsuarioAsync(e, "trasp-sin", "rep.inventario.consultar"),
            await EscenarioCatalogo.UsuarioAsync(e, "trasp-nada", "rep.compras.consultar", "cat.costo.consultar"));
        await TraspasoAsync(w, S1, S2, "TR-1", "cerrado", 3, 5, (3, 12), 10m, 7m, 2m, 12.34m);
        await TraspasoAsync(w, S1, S2, "TR-2", "enviado", 3, 8, null, 5m, 0m, 0m, 12.34m);
        await TraspasoAsync(w, S1, S2, "TR-0", "enviado", 2, 10, null, 3m, 0m, 0m, 12.34m);
        await TraspasoAsync(w, S2, S1, "TR-9", "enviado", 3, 9, null, 6m, 1m, 1m, 12.34m);
        await EntranteAsync(w, S1, S2, "TR-9", "recibido_parcial", 6m, 1m, 1m);
        await EntranteAsync(w, S1, S2, "TR-8", "cerrado", 50m, 40m, 0m);
        return w;
    }

    [Fact(Timeout = 280_000)]
    public async Task BR_REP_001_traspasos_es_lo_enviado_de_la_sucursal_en_el_periodo_con_dias_en_transito_y_nombres()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        var r = await w.VerAsync("traspasos", "?" + Periodo);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var filas = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal(["TR-1", "TR-2"], filas.Select(f => f.GetProperty("folio").GetString()));
        Assert.Equal(("Sucursal Uno", "Sucursal Dos", "cerrado"), (filas[0].GetProperty("origen").GetString(), filas[0].GetProperty("destino").GetString(), filas[0].GetProperty("estado").GetString()));
        Assert.Equal((10m, 7m, 2m, 3m), (D(filas[0], "enviado"), D(filas[0], "recibido"), D(filas[0], "danado"), D(filas[0], "diferencia")));
        Assert.Equal(JsonValueKind.Null, filas[0].GetProperty("diasEnTransito").ValueKind);
        Assert.Equal((5m, 0m, 5m, 12), (D(filas[1], "enviado"), D(filas[1], "recibido"), D(filas[1], "diferencia"), filas[1].GetProperty("diasEnTransito").GetInt32()));
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal((2, 15m, 7m, 2m, 8m), (t.GetProperty("traspasos").GetInt32(), D(t, "enviado"), D(t, "recibido"), D(t, "danado"), D(t, "diferencia")));
        Assert.Equal(2, r.Cuerpo.GetProperty("total").GetInt32());
        Assert.DoesNotContain("TR-9", r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("TR-0", r.Texto, StringComparison.Ordinal);

        var soloEnviados = await w.VerAsync("traspasos", $"?{Periodo}&estado=enviado");
        Assert.Equal(["TR-2"], soloEnviados.Cuerpo.GetProperty("datos").EnumerateArray().Select(f => f.GetProperty("folio").GetString()));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await w.VerAsync("traspasos", $"?{Periodo}&estado=inventado")).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await w.VerAsync("traspasos", $"?{Periodo}&sucursalDestinoId={S3}")).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await w.VerAsync("traspasos", $"?{Periodo}&sucursalDestinoId={Guid.NewGuid()}")).Estado);
    }

    [Fact(Timeout = 280_000)]
    public async Task BR_REP_001_en_transito_es_lo_enviado_menos_recibido_y_danado_hacia_la_sucursal_y_sin_los_cerrados()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        var r = await w.VerAsync("en-transito");
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var fila = Assert.Single(r.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(("COM-1", "Sucursal Uno", 4m), (fila.GetProperty("codigo").GetString(), fila.GetProperty("destino").GetString(), D(fila, "enTransito")));
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal((1, 4m), (t.GetProperty("productos").GetInt32(), D(t, "enTransito")));
        Assert.Equal(HttpStatusCode.NotFound, (await w.VerAsync("en-transito", $"?sucursalDestinoId={S3}")).Estado);
        Assert.Empty((await w.VerAsync("en-transito", $"?conceptoId={Guid.NewGuid()}")).Cuerpo.GetProperty("datos").EnumerateArray());
    }

    [Fact(Timeout = 280_000)]
    public async Task BR_REP_001_diferencias_son_faltantes_y_danos_de_los_cerrados_del_periodo_con_costo_solo_con_permiso()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        var r = await w.VerAsync("diferencias-traspaso", "?" + Periodo);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        var fila = Assert.Single(r.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(("TR-1", "COM-1", "Sucursal Uno", "Sucursal Dos"), (fila.GetProperty("folio").GetString(), fila.GetProperty("codigo").GetString(), fila.GetProperty("origen").GetString(), fila.GetProperty("destino").GetString()));
        Assert.Equal((10m, 7m, 2m, 1m), (D(fila, "enviado"), D(fila, "recibido"), D(fila, "danado"), D(fila, "faltante")));
        Assert.Equal((12.34m, 12.34m, 24.68m), (D(fila, "costoEnvio"), D(fila, "valorFaltante"), D(fila, "valorDanado")));
        Assert.Equal(JsonValueKind.Null, fila.GetProperty("ajusteFolio").ValueKind);
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal((1m, 12.34m, 24.68m), (D(t, "faltante"), D(t, "valorFaltante"), D(t, "valorDanado")));
        Assert.Empty((await w.VerAsync("diferencias-traspaso", "?desde=2026-04-01&hasta=2026-04-30")).Cuerpo.GetProperty("datos").EnumerateArray());
    }

    [Fact(Timeout = 280_000)]
    public async Task CP_REP_61_sin_cat_costo_consultar_no_viaja_costo_ni_valor_pero_si_las_cantidades_y_el_orden_por_costo_es_422()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        var r = await w.VerAsync("diferencias-traspaso", "?" + Periodo, w.SinCosto);
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        foreach (var prohibido in new[] { "costoEnvio", "valorFaltante", "valorDanado", "12.34", "24.68" })
        {
            Assert.DoesNotContain(prohibido, r.Texto, StringComparison.Ordinal);
        }

        Assert.Equal(1m, D(Assert.Single(r.Cuerpo.GetProperty("datos").EnumerateArray()), "faltante"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await w.VerAsync("diferencias-traspaso", $"?{Periodo}&orden=valorFaltante", w.SinCosto)).Estado);
        foreach (var (reporte, consulta) in new[] { ("traspasos", "?" + Periodo), ("en-transito", string.Empty) })
        {
            var otro = await w.VerAsync(reporte, consulta, w.SinCosto);
            Assert.Equal(HttpStatusCode.OK, otro.Estado);
            Assert.DoesNotContain("12.34", otro.Texto, StringComparison.Ordinal);
        }
    }

    [Fact(Timeout = 280_000)]
    public async Task BR_CORE_003_sin_rep_inventario_consultar_los_reportes_de_traspasos_son_403_y_no_aparecen_en_la_lista()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        foreach (var reporte in new[] { "traspasos", "en-transito", "diferencias-traspaso" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await w.VerAsync(reporte, "?" + Periodo, w.SinPermiso)).Estado);
        }

        var sin = await w.E.ObtenerAsync("/api/v1/rep", w.SinPermiso);
        Assert.DoesNotContain(sin.Cuerpo.GetProperty("datos").EnumerateArray(), x => x.GetProperty("reporte").GetString() is "traspasos" or "en-transito" or "diferencias-traspaso");
        var con = await w.E.ObtenerAsync("/api/v1/rep", w.ConCosto);
        var claves = con.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("reporte").GetString()!).ToList();
        Assert.Contains("traspasos", claves);
        Assert.Contains("en-transito", claves);
        Assert.Contains("diferencias-traspaso", claves);
    }

    [Fact(Timeout = 280_000)]
    public async Task AC_IT056_8_la_sucursal_destino_de_los_reportes_de_traspasos_ofrece_las_sucursales_activas_de_la_empresa_y_ninguna_de_otra()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        var lista = await w.E.ObtenerAsync("/api/v1/rep", w.ConCosto);
        foreach (var reporte in new[] { "traspasos", "en-transito", "diferencias-traspaso" })
        {
            var definicion = lista.Cuerpo.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("reporte").GetString() == reporte);
            var filtro = definicion.GetProperty("filtros").EnumerateArray().Single(f => f.GetProperty("clave").GetString() == "sucursalDestinoId");
            Assert.True(filtro.GetProperty("conOpciones").GetBoolean(), $"{reporte}/sucursalDestinoId sin opciones");
            var r = await w.E.ObtenerAsync($"/api/v1/rep/{reporte}/opciones/sucursalDestinoId?{Periodo}", w.ConCosto);
            Assert.Equal(HttpStatusCode.OK, r.Estado);
            var datos = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
            var ids = datos.Select(d => d.GetProperty("id").GetString()).ToList();
            Assert.Contains(S1.ToString(), ids);
            Assert.Contains(S2.ToString(), ids);
            Assert.DoesNotContain(S3.ToString(), ids);
            Assert.All(datos, d => Assert.False(string.IsNullOrWhiteSpace(d.GetProperty("nombre").GetString())));
        }
    }
}
