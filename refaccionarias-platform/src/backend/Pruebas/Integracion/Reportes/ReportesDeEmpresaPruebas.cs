using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Reportes.Aplicacion;
using Plataforma.Reportes.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-056 parte 1, SPEC-REP-001 §6.1 punto 1 y §2.2: totales de <c>alcance=empresa</c> (los derivados no se suman), orden global entre sucursales, redondeo y zonas horarias.
/// Los esperados están escritos a mano a partir del conjunto de <see cref="ConjuntoDeVentas"/>.
/// </summary>
public sealed class ReportesDeEmpresaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static decimal D(JsonElement e, string p) => e.GetProperty(p).GetDecimal();

    private static async Task MoverAsync(ConjuntoDeVentas c, string where)
    {
        var destino = $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')";
        await c.E.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0");
        await c.E.EjecutarAsync($"UPDATE ven_devolucion SET {destino} WHERE documento_id IN (SELECT id FROM (SELECT id FROM ven_documento WHERE {where}) x)");
        await c.E.EjecutarAsync($"UPDATE ven_cancelacion SET {destino} WHERE documento_id IN (SELECT id FROM (SELECT id FROM ven_documento WHERE {where}) x)");
        await c.E.EjecutarAsync($"UPDATE ven_documento SET {destino} WHERE {where}");
        await c.E.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 1");
    }

    private static async Task<(string Clave, JsonElement Cuerpo)> EmpresaAsync(ConjuntoDeVentas c, string reporte, string consulta = "")
    {
        var r = await c.ConsultarAsync(reporte, "2026-11-30", "2026-12-03", consulta: "&alcance=empresa&tamano=200" + consulta);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return (reporte, r.Cuerpo);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_REP_001_alcance_de_empresa_recalcula_los_porcentajes_con_los_totales_sumados_y_no_los_suma()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        // Descuento 15.80 en la venta A (base 155.00, 10.19 %) y 17.20 en la E (base 400.00, 4.30 %): su suma, 14.49, no es el porcentaje de la empresa.
        await c.E.EjecutarAsync("UPDATE ven_documento SET descuento_total = 15.80 WHERE total = 139.20");
        await c.E.EjecutarAsync("UPDATE ven_documento SET descuento_total = 17.20 WHERE total = 382.80");
        await MoverAsync(c, "total = 382.80");   // E y sus dos devoluciones (255.20 de 382.80, 66.67 %) a la otra sucursal; el resto queda en la de la sesión (0.00 %)

        var (_, cuerpo) = await EmpresaAsync(c, "vendedores");
        var t = cuerpo.GetProperty("totales");

        Assert.Equal(1293.40m, D(t, "ventaBruta"));
        Assert.Equal(255.20m, D(t, "devuelto"));
        Assert.Equal(33.00m, D(t, "descuento"));
        Assert.Equal(19.73m, D(t, "porcentajeDevuelto"));    // 255.20 / 1,293.40; sumar las sucursales daría 66.67
        Assert.Equal(2.49m, D(t, "descuentoPromedio"));      // 33.00 / (33.00 + 1,293.40); sumar las sucursales daría 14.49
        Assert.Equal(2, t.GetProperty("devoluciones").GetInt32());
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_REP_001_todo_total_de_todo_reporte_declara_si_se_suma_o_se_deriva_y_uno_sin_declarar_falla()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;
        await MoverAsync(c, "total = 139.20");

        foreach (var d in ReportesDeVentasDefinidos.Todos)
        {
            var (_, cuerpo) = await EmpresaAsync(c, d.Clave, d.Clave == "ventas" ? "&agrupar=dia" : string.Empty);
            var declarados = d.TotalesDeclarados.Select(x => x.Clave).ToHashSet();
            Assert.Equal(d.TotalesDeclarados.Count, declarados.Count);
            foreach (var clave in cuerpo.GetProperty("totales").EnumerateObject().Select(p => p.Name))
            {
                Assert.True(declarados.Contains(clave), $"El total '{clave}' de '{d.Clave}' no declara si se suma o se deriva.");
            }

            Assert.All(d.TotalesDeclarados.Where(x => x.Naturaleza == NaturalezaDeTotal.Derivado), x => Assert.NotNull(x.Formula));
        }

        var sinDeclarar = new Dictionary<string, object?> { ["documentos"] = 1L, ["maximoDeAlgo"] = 5m };
        var ex = Assert.Throws<InvalidOperationException>(() => ConsultarReportes.JuntarTotales(ReportesDeVentasDefinidos.Ventas, [sinDeclarar, sinDeclarar]));
        Assert.Contains("maximoDeAlgo", ex.Message, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_REP_001_con_orden_pedido_las_filas_se_ordenan_entre_sucursales_y_despues_se_pagina()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;
        await MoverAsync(c, "total = 139.20 OR total = 382.80");
        // Por producto y sucursal (ventaBruta): S1 P2 127.60, S2 P1 139.20, S1 P1 278.40, S1 P3 365.40, S2 P2 382.80.

        static List<decimal> Brutas(JsonElement cuerpo) => [.. cuerpo.GetProperty("datos").EnumerateArray().Select(f => D(f, "ventaBruta"))];
        async Task<List<decimal>> PaginasAsync(string orden)
        {
            var todas = new List<decimal>();
            foreach (var pagina in new[] { 1, 2, 3 })
            {
                var r = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", consulta: $"&alcance=empresa&agrupar=producto&orden={orden}&tamano=2&pagina={pagina}");
                Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
                Assert.Equal(5, r.Cuerpo.GetProperty("total").GetInt32());
                todas.AddRange(Brutas(r.Cuerpo));
            }

            return todas;
        }

        Assert.Equal([127.60m, 139.20m, 278.40m, 365.40m, 382.80m], await PaginasAsync("ventaBruta"));
        Assert.Equal([382.80m, 365.40m, 278.40m, 139.20m, 127.60m], await PaginasAsync("-ventaBruta"));

        // Empates (el número de documentos) se desempatan por sucursal y no se mezclan dentro de la página.
        var empates = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", consulta: "&alcance=empresa&agrupar=producto&orden=documentos&tamano=200");
        var filas = empates.Cuerpo.GetProperty("datos").EnumerateArray().Select(f => (Docs: f.GetProperty("documentos").GetInt32(), Sucursal: f.GetProperty("sucursal").GetString()!)).ToList();
        Assert.Equal(5, filas.Count);
        Assert.Equal(filas.OrderBy(f => f.Docs).ThenBy(f => f.Sucursal, StringComparer.Ordinal), filas);
        Assert.Contains(filas.GroupBy(f => f.Docs), g => g.Select(x => x.Sucursal).Distinct().Count() == 2);   // hay un empate entre sucursales

        // Sin orden pedido: por sucursal (por nombre) y en su orden natural.
        var natural = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", consulta: "&alcance=empresa&agrupar=producto&tamano=200");
        var sucursales = natural.Cuerpo.GetProperty("datos").EnumerateArray().Select(f => f.GetProperty("sucursal").GetString()!).ToList();
        Assert.Equal(sucursales.OrderBy(s => s, StringComparer.Ordinal), sucursales);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_REP_001_el_lugar_de_mas_vendidos_es_el_del_conjunto_de_las_sucursales()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;
        await MoverAsync(c, "total = 139.20 OR total = 382.80");
        // Neta por sucursal: S1 P3 162.40, S2 P1 139.20, S1 P2 127.60 y S2 P2 127.60 (empate: por sucursal).

        var r = await c.ConsultarAsync("mas-vendidos", "2026-11-30", "2026-12-03", consulta: "&alcance=empresa&tamano=200");
        var segunda = await c.ConsultarAsync("mas-vendidos", "2026-11-30", "2026-12-03", consulta: "&alcance=empresa&tamano=2&pagina=2");

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var filas = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal([1, 2, 3, 4], filas.Select(f => f.GetProperty("lugar").GetInt32()));
        Assert.Equal([162.40m, 139.20m, 127.60m, 127.60m], filas.Select(f => D(f, "ventaNeta")));
        Assert.Equal(filas.Skip(2).Select(f => f.GetProperty("sucursal").GetString()!).OrderBy(s => s, StringComparer.Ordinal), filas.Skip(2).Select(f => f.GetProperty("sucursal").GetString()!));
        Assert.Equal([3, 4], segunda.Cuerpo.GetProperty("datos").EnumerateArray().Select(f => f.GetProperty("lugar").GetInt32()));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_REP_001_el_redondeo_es_la_diferencia_entre_los_documentos_y_la_agrupacion_y_no_pasa_de_un_centavo_por_fila()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;
        // La línea de la venta A vale 139.205 (base con 6 decimales): el grupo del producto se lleva a 139.21 y el documento sigue valiendo 139.20.
        await c.E.EjecutarAsync("UPDATE ven_documento_linea SET base = base + 0.005 WHERE documento_id IN (SELECT id FROM ven_documento WHERE total = 139.20)");

        var porProducto = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", consulta: "&agrupar=producto");
        var porDia = await c.ConsultarAsync("ventas", "2026-11-30", "2026-12-03", consulta: "&agrupar=dia");

        Assert.True(porProducto.Estado == HttpStatusCode.OK, porProducto.Texto);
        var filas = porProducto.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        var t = porProducto.Cuerpo.GetProperty("totales");
        var suma = filas.Sum(f => D(f, "ventaNeta"));
        Assert.Equal(556.80m, D(t, "ventaNeta"));                                  // los documentos
        Assert.Contains(139.21m, filas.Select(f => D(f, "ventaNeta")));
        Assert.Equal(-0.01m, D(t, "redondeo"));
        Assert.Equal(D(t, "ventaNeta") - suma, D(t, "redondeo"));                   // exactamente la diferencia
        Assert.True(Math.Abs(D(t, "redondeo")) <= 0.01m * filas.Count);
        Assert.All(filas, f => Assert.Equal(f.GetProperty("ventaNeta").GetDecimal(), Math.Round(f.GetProperty("ventaNeta").GetDecimal(), 2)));
        Assert.Equal(0m, D(porDia.Cuerpo.GetProperty("totales"), "redondeo"));      // por documento no hay diferencia
    }

    private static string Utc(int a, int m, int d, int h, int min) => $"{a:0000}-{m:00}-{d:00} {h:00}:{min:00}:00.000";

    private static async Task<Dictionary<string, decimal>> DiasAsync(ConjuntoDeVentas c, string zona, string desde, string hasta, params (string Total, string Utc)[] documentos)
    {
        await c.E.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = '{zona}'");
        await c.E.EjecutarAsync("UPDATE ven_documento SET creado_en = '2030-01-01 00:00:00.000'");
        await c.E.EjecutarAsync("UPDATE ven_cancelacion SET creado_en = '2030-01-01 00:00:00.000'");
        await c.E.EjecutarAsync("UPDATE ven_devolucion SET creado_en = '2030-01-01 00:00:00.000'");
        foreach (var (total, utc) in documentos)
        {
            await c.E.EjecutarAsync($"UPDATE ven_documento SET creado_en = '{utc}' WHERE total = {total}");
        }

        var r = await c.ConsultarAsync("ventas", desde, hasta, consulta: "&agrupar=dia&tamano=200");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(zona, r.Cuerpo.GetProperty("periodo").GetProperty("zona").GetString());
        return r.Cuerpo.GetProperty("datos").EnumerateArray().Where(f => D(f, "ventaBruta") != 0m).ToDictionary(f => f.GetProperty("dia").GetString()!, f => D(f, "ventaBruta"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_REP_001_los_dias_se_asignan_en_la_zona_de_la_empresa_tambien_en_el_dia_del_cambio_de_horario_y_al_otro_lado_de_la_fecha()
    {
        var c = await ConjuntoDeVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var _ = c.E;

        // America/Tijuana, 1 nov 2026: el horario de verano termina y el día dura 25 horas (de las 07:00 UTC del 1 a las 08:00 UTC del 2).
        var tijuana = await DiasAsync(c, "America/Tijuana", "2026-10-31", "2026-11-02",
            ("139.20", Utc(2026, 11, 1, 6, 59)), ("249.40", Utc(2026, 11, 1, 7, 0)), ("203.00", Utc(2026, 11, 2, 7, 59)), ("278.40", Utc(2026, 11, 2, 8, 0)));
        Assert.Equal(new Dictionary<string, decimal> { ["2026-10-31"] = 139.20m, ["2026-11-01"] = 249.40m + 203.00m, ["2026-11-02"] = 278.40m }, tijuana);

        // America/New_York, 8 mar 2026: el horario de verano empieza y el día dura 23 horas (de las 05:00 UTC del 8 a las 04:00 UTC del 9).
        var nuevaYork = await DiasAsync(c, "America/New_York", "2026-03-07", "2026-03-09",
            ("139.20", Utc(2026, 3, 8, 4, 59)), ("249.40", Utc(2026, 3, 8, 5, 0)), ("203.00", Utc(2026, 3, 9, 3, 59)), ("278.40", Utc(2026, 3, 9, 4, 0)));
        Assert.Equal(new Dictionary<string, decimal> { ["2026-03-07"] = 139.20m, ["2026-03-08"] = 249.40m + 203.00m, ["2026-03-09"] = 278.40m }, nuevaYork);

        // Pacific/Auckland (UTC+13 en diciembre): a las 11:30 UTC del 3 ya es 4 de diciembre allá, aunque el servidor (UTC) siga en el 3.
        var auckland = await DiasAsync(c, "Pacific/Auckland", "2026-12-03", "2026-12-04",
            ("139.20", Utc(2026, 12, 3, 10, 59)), ("249.40", Utc(2026, 12, 3, 11, 30)));
        Assert.Equal(new Dictionary<string, decimal> { ["2026-12-03"] = 139.20m, ["2026-12-04"] = 249.40m }, auckland);

        // Pacific/Honolulu (UTC-10): las 09:59 UTC del 4 son las 23:59 del 3 allá; el servidor ya está en el 4.
        var honolulu = await DiasAsync(c, "Pacific/Honolulu", "2026-12-03", "2026-12-04",
            ("203.00", Utc(2026, 12, 4, 9, 59)), ("278.40", Utc(2026, 12, 4, 10, 0)));
        Assert.Equal(new Dictionary<string, decimal> { ["2026-12-03"] = 203.00m, ["2026-12-04"] = 278.40m }, honolulu);
    }
}
