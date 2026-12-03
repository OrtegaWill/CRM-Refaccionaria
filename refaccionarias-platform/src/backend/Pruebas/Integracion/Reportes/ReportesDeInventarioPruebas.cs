using System.Net;
using System.Text.Json;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 2, SPEC-REP-001 §2.3 y §2.6 (I10, I11). Datos creados solo por la API y los casos de uso; totales escritos a mano. Zona America/Mexico_City (UTC-6). Productos: A (precio 127.60, costo 12.3456,
/// 100 al abrir) y B (precio 40.60, costo 7.1234, 40 al abrir). Se abre el 30 nov 12:00 UTC; venta de 2 A a las 05:59 UTC del 1 dic (23:59 del 30 nov locales) y de 3 B a las 06:01 UTC (00:01 del 1 dic locales).
/// Hoy es el 3 dic. Existencias de hoy: A 98 (valor 1,209.87) y B 37 (263.57); al cierre del 30 nov locales: A 98 y B 40 (284.94).
/// </summary>
public sealed class ReportesDeInventarioPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static decimal D(JsonElement e, string p) => e.GetProperty(p).GetDecimal();

    private static JsonElement Fila(JsonElement r, string codigo) => r.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("codigo").GetString() == codigo);

    private sealed record Mundo(MundoDeCorrecciones M, string A, string B, string ConCosto, string SinCosto)
    {
        public Task<RespuestaHttp> VerAsync(string reporte, string consulta = "", string? token = null) => M.E.ObtenerAsync($"/api/v1/rep/{reporte}{consulta}", token ?? ConCosto);
    }

    private async Task<Mundo> MundoAsync()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        await e.EjecutarAsync("UPDATE core_empresa SET zona_horaria = 'America/Mexico_City'");
        var a = await e.ProductoAsync(m.T, "INV-A", 127.60m, existencia: 100m, costo: 12.3456m);
        var b = await e.ProductoAsync(m.T, "INV-B", 40.60m, existencia: 40m, costo: 7.1234m);
        var conCosto = await EscenarioCatalogo.UsuarioAsync(e, "inv-costo", "rep.inventario.consultar", "cat.costo.consultar");
        var sinCosto = await EscenarioCatalogo.UsuarioAsync(e, "inv-sin", "rep.inventario.consultar");
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 5, 59, 0, TimeSpan.Zero);
        _ = await m.VenderAsync([new LineaDePrueba(a, 2)]);
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 6, 1, 0, TimeSpan.Zero);
        _ = await m.VenderAsync([new LineaDePrueba(b, 3)]);
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 3, 15, 0, 0, TimeSpan.Zero);
        return new Mundo(m, a, b, conCosto, sinCosto);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_REP_001_I10_existencias_valuadas_a_centavos_y_a_una_fecha_en_la_zona_de_la_sucursal_no_en_UTC()
    {
        var w = await MundoAsync();
        using var marco = w.M.E;

        var hoy = await w.VerAsync("existencias");
        Assert.True(hoy.Estado == HttpStatusCode.OK, hoy.Texto);
        Assert.Equal(98m, D(Fila(hoy.Cuerpo, "INV-A"), "existencia"));
        Assert.Equal(12.3456m, D(Fila(hoy.Cuerpo, "INV-A"), "costoPromedio"));
        Assert.Equal(1209.87m, D(Fila(hoy.Cuerpo, "INV-A"), "valor"));
        Assert.Equal(37m, D(Fila(hoy.Cuerpo, "INV-B"), "existencia"));
        Assert.Equal(263.57m, D(Fila(hoy.Cuerpo, "INV-B"), "valor"));
        var t = hoy.Cuerpo.GetProperty("totales");
        Assert.Equal(1473.44m, D(t, "valor"));
        Assert.Equal(D(t, "valor"), D(t, "valorPositivo") + D(t, "valorNegativo"));
        Assert.Equal(0, t.GetProperty("sinCosto").GetInt32());

        // I10: con la fecha de hoy da lo mismo que al momento.
        var conFecha = await w.VerAsync("existencias", "?fecha=2026-12-03");
        Assert.Equal(1473.44m, D(conFecha.Cuerpo.GetProperty("totales"), "valor"));
        Assert.False(Fila(conFecha.Cuerpo, "INV-A").TryGetProperty("reservado", out _));

        // Al cierre del 30 nov LOCAL entra la venta de las 23:59 locales (05:59 UTC del 1 dic): A 98. Con el día UTC sería 100 (mutación: valuar a la fecha UTC).
        var cierre = await w.VerAsync("existencias", "?fecha=2026-11-30");
        Assert.Equal(98m, D(Fila(cierre.Cuerpo, "INV-A"), "existencia"));
        Assert.Equal(1209.87m, D(Fila(cierre.Cuerpo, "INV-A"), "valor"));
        Assert.Equal(40m, D(Fila(cierre.Cuerpo, "INV-B"), "existencia"));
        Assert.Equal(284.94m, D(Fila(cierre.Cuerpo, "INV-B"), "valor"));
        Assert.Equal(1494.81m, D(cierre.Cuerpo.GetProperty("totales"), "valor"));

        Assert.Equal(422, (int)(await w.VerAsync("existencias", "?fecha=2026-12-04")).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_REP_001_sin_cat_costo_consultar_no_hay_costo_ni_valor_en_columnas_totales_orden_ni_texto()
    {
        var w = await MundoAsync();
        using var marco = w.M.E;
        foreach (var consulta in new[] { string.Empty, "?fecha=2026-11-30" })
        {
            var r = await w.VerAsync("existencias", consulta, w.SinCosto);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            foreach (var prohibido in new[] { "costoPromedio", "valor", "sinCosto", "12.3456", "7.1234", "1209.87", "263.57", "1473.44" })
            {
                Assert.DoesNotContain(prohibido, r.Texto, StringComparison.Ordinal);
            }
        }

        Assert.Equal(422, (int)(await w.VerAsync("existencias", "?orden=valor", w.SinCosto)).Estado);
        var sin = await w.VerAsync("sin-movimiento", "?dias=1", w.SinCosto);
        Assert.DoesNotContain("valor", sin.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_REP_001_I11_kardex_inicial_mas_entradas_menos_salidas_es_el_final_y_el_final_es_el_inicial_del_siguiente()
    {
        var w = await MundoAsync();
        using var marco = w.M.E;
        var nov = await w.VerAsync("kardex-resumido", "?desde=2026-11-30&hasta=2026-11-30");
        Assert.True(nov.Estado == HttpStatusCode.OK, nov.Texto);
        var a = Fila(nov.Cuerpo, "INV-A");
        Assert.Equal((0m, 100m, 2m, 98m), (D(a, "inicial"), D(a, "entradas"), D(a, "salidas"), D(a, "final")));
        var b = Fila(nov.Cuerpo, "INV-B");
        Assert.Equal((0m, 40m, 0m, 40m), (D(b, "inicial"), D(b, "entradas"), D(b, "salidas"), D(b, "final")));

        var dic = await w.VerAsync("kardex-resumido", "?desde=2026-12-01&hasta=2026-12-03");
        var a2 = Fila(dic.Cuerpo, "INV-A");
        Assert.Equal((98m, 0m, 0m, 98m), (D(a2, "inicial"), D(a2, "entradas"), D(a2, "salidas"), D(a2, "final")));
        var b2 = Fila(dic.Cuerpo, "INV-B");
        Assert.Equal((40m, 0m, 3m, 37m), (D(b2, "inicial"), D(b2, "entradas"), D(b2, "salidas"), D(b2, "final")));
        Assert.Equal(D(b, "final"), D(b2, "inicial"));
        Assert.Equal(D(Fila((await w.VerAsync("existencias")).Cuerpo, "INV-B"), "existencia"), D(b2, "final"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_REP_001_sin_movimiento_cuenta_dias_locales_solo_con_salidas_de_venta_y_por_agotarse_usa_el_punto_de_reorden()
    {
        var w = await MundoAsync();
        using var marco = w.M.E;
        var uno = await w.VerAsync("sin-movimiento", "?dias=1");
        Assert.Equal(3, Fila(uno.Cuerpo, "INV-A").GetProperty("diasSinSalida").GetInt32());   // última salida el 30 nov local
        Assert.Equal(2, Fila(uno.Cuerpo, "INV-B").GetProperty("diasSinSalida").GetInt32());   // última salida el 1 dic local
        var tres = await w.VerAsync("sin-movimiento", "?dias=3");
        Assert.Single(tres.Cuerpo.GetProperty("datos").EnumerateArray());                      // los últimos 3 días locales empiezan el 1 dic 00:00 locales: B salió a las 00:01
        Assert.Equal("INV-A", tres.Cuerpo.GetProperty("datos")[0].GetProperty("codigo").GetString());
        Assert.Equal(422, (int)(await w.VerAsync("sin-movimiento", "?dias=0")).Estado);
        Assert.Equal(422, (int)(await w.VerAsync("sin-movimiento")).Estado);

        // Por agotarse: A con punto de reorden 100 y máximo 120 (disponible 98 → sugerido 22); B sin punto de reorden: aviso.
        await w.M.E.EjecutarAsync(
            "INSERT INTO inv_producto_almacen (id, empresa_id, sucursal_id, concepto_id, almacen_id, minimo, maximo, punto_reorden, creado_en) VALUES "
            + $"(UUID_TO_BIN('{Guid.NewGuid()}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UUID_TO_BIN('{w.A}'), UUID_TO_BIN('{w.M.T.Almacen}'), 50, 120, 100, UTC_TIMESTAMP(3))");
        var pa = await w.VerAsync("por-agotarse");
        Assert.True(pa.Estado == HttpStatusCode.OK, pa.Texto);
        var fila = Fila(pa.Cuerpo, "INV-A");
        Assert.Equal(22m, D(fila, "sugerido"));
        Assert.Equal(100m, D(fila, "puntoReorden"));
        Assert.Single(pa.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Contains(pa.Cuerpo.GetProperty("avisos").EnumerateArray(), x => x.GetProperty("codigo").GetString() == "rep.inventario.sin_punto_reorden");
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_REP_001_existencia_negativa_se_valua_con_signo_y_aparece_en_negativos()
    {
        var w = await MundoAsync();
        using var marco = w.M.E;
        var e = w.M.E;
        var admin = await e.AdminAsync("invadmin");
        var sup = await e.UsuarioAsync("invsup", PermisosDeInventarios.NegativoAutorizar);
        await e.NegativoPermitidoAsync(admin, true);
        var origen = EscenarioInventarios.Linea("ven.documento_linea");
        var pide = await Assert.ThrowsAsync<Plataforma.Core.Contratos.RequiereAutorizacionException>(() => e.SalidaAsync(admin, w.B, w.M.T.Almacen, 40m, origen));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{pide.Solicitud.SolicitudId}/aprobar", sup, new { motivo = "Cliente de confianza" })).Estado);
        var ok = await e.SalidaAsync(admin, w.B, w.M.T.Almacen, 40m, origen, pide.Solicitud.SolicitudId);
        Assert.True(ok.EsCorrecto, ok.Error?.Mensaje);

        var existencias = await w.VerAsync("existencias");
        var b = Fila(existencias.Cuerpo, "INV-B");
        Assert.Equal(-3m, D(b, "existencia"));
        Assert.True(b.GetProperty("negativa").GetBoolean());
        Assert.Equal(-21.37m, D(b, "valor"));                       // -3 x 7.1234 = -21.3702
        var t = existencias.Cuerpo.GetProperty("totales");
        Assert.Equal(-21.37m, D(t, "valorNegativo"));
        Assert.Equal(1209.87m, D(t, "valorPositivo"));
        Assert.Equal(1188.50m, D(t, "valor"));

        var negativos = await w.VerAsync("negativos");
        var n = Fila(negativos.Cuerpo, "INV-B");
        Assert.Equal((3m, 0m, 3m, -3m), (D(n, "cantidad"), D(n, "regularizada"), D(n, "pendiente"), D(n, "existenciaActual")));
        Assert.Equal(JsonValueKind.Object, n.GetProperty("autorizador").ValueKind);
        Assert.Equal(HttpStatusCode.OK, (await w.VerAsync("reservas")).Estado);
    }
}
