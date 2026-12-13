using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Finanzas;
using Plataforma.Pruebas.Integracion.Inventarios;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-469, SPEC-REP-002 §5.1, CP-REP-57, BR-REP-001, BR-CORE-001 y BR-CORE-003: por pagar y antigüedad por HTTP, con cifras escritas a mano (literales propios, L4). Datos ficticios; hoy y corte son el 20 mar 2026.
/// Proveedor: A1 100.10 (vence 21), A2 200.20 (vence 20), A3 300.30 (19), A4 400.40 con pago de 50.05 (10), A5 500.50 (9), A6 600.60 (1 ene); saldado, de otra sucursal y emitido después del corte no cuentan.
/// Rangos «1-10,11-30»: por vencer 300.30; rango 1 = 300.30 + 350.35 = 650.65; rango 2 = 500.50; fuera de rango 600.60; saldo 2052.05; saldo a favor 33.33.
/// </summary>
public sealed class ReportesDePagarPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Mundo(EscenarioDeSesion E, string Lector, string LectorCobrar, string SinPermiso) : IDisposable
    {
        public void Dispose() => E.Dispose();
    }

    private static decimal D(JsonElement e, string p) => e.GetProperty(p).GetDecimal();

    private static async Task<Guid> DocAsync(EscenarioDeSesion e, string token, string proveedor, decimal importe, string folio, DateOnly vence, DateOnly? fecha = null)
    {
        var r = await e.RegistrarAsync(token, proveedor, importe, folio: folio, fecha: fecha ?? new DateOnly(2025, 12, 1), vence: vence);
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        return r.Valor.DocumentoPorPagarId;
    }

    private static async Task ParametroAsync(EscenarioDeSesion e, string? valor)
    {
        // La definición no se inserta aquí: la trae el producto (migración rep/0003; IT-563).
        await e.EjecutarAsync("DELETE FROM core_parametro_valor WHERE parametro_id = (SELECT id FROM core_parametro_definicion WHERE codigo = 'rep.antiguedad.rangos')");
        if (valor is not null)
        {
            await e.EjecutarAsync($"INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) SELECT UUID_TO_BIN(UUID()), id, 'empresa', UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{valor}', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'rep.antiguedad.rangos'");
        }
    }

    private async Task<Mundo> MundoAsync()
    {
        var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        e.Reloj.Ahora = new DateTimeOffset(2026, 3, 20, 12, 0, 0, TimeSpan.Zero);
        var admin = await e.UsuarioCxpAsync("admin");
        var proveedor = await e.ProveedorAsync(admin, "Proveedor Ficticio Reportes");
        _ = await DocAsync(e, admin, proveedor, 100.10m, "A1", new DateOnly(2026, 3, 21));
        _ = await DocAsync(e, admin, proveedor, 200.20m, "A2", new DateOnly(2026, 3, 20));
        _ = await DocAsync(e, admin, proveedor, 300.30m, "A3", new DateOnly(2026, 3, 19));
        var parcial = await DocAsync(e, admin, proveedor, 400.40m, "A4", new DateOnly(2026, 3, 10));
        await e.AplicarComoPagoAsync(parcial, 50.05m);
        _ = await DocAsync(e, admin, proveedor, 500.50m, "A5", new DateOnly(2026, 3, 9));
        _ = await DocAsync(e, admin, proveedor, 600.60m, "A6", new DateOnly(2026, 1, 1));
        var saldado = await DocAsync(e, admin, proveedor, 77.77m, "A7", new DateOnly(2026, 3, 1));
        await e.AplicarComoPagoAsync(saldado, 77.77m);
        await e.EjecutarAsync($"UPDATE fin_documento_pagar SET estado = 'saldado' WHERE id = UUID_TO_BIN('{saldado}')");
        var ajena = await DocAsync(e, admin, proveedor, 811.11m, "A8", new DateOnly(2026, 3, 15));
        await e.EjecutarAsync($"UPDATE fin_documento_pagar SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{ajena}')");
        _ = await DocAsync(e, admin, proveedor, 900.90m, "A9", new DateOnly(2026, 4, 1), new DateOnly(2026, 3, 25));
        _ = await e.ComoAsync(admin, s => s.GetRequiredService<IPorPagar>().RegistrarSaldoFavorAsync(
            Guid.Parse(proveedor), new OrigenDeOperacion("com.nota_credito_proveedor", Guid.CreateVersion7()), 33.33m, CancellationToken.None));

        var cliente = await e.ClienteAsync(admin, "Cliente Ficticio Reportes");
        _ = await e.LineaOkAsync(admin, cliente, 100_000m, 30);
        var d1 = await e.VentaConFolioAsync(admin, cliente, 100.01m, 1);
        var d2 = await e.VentaConFolioAsync(admin, cliente, 200.02m, 2);
        await e.EjecutarAsync($"UPDATE fin_documento_cobrar SET vence = '2026-03-19', fecha_documento = '2026-03-01' WHERE id = UUID_TO_BIN('{d1.DocumentoPorCobrarId}')");
        await e.EjecutarAsync($"UPDATE fin_documento_cobrar SET vence = '2026-02-01', fecha_documento = '2026-01-15' WHERE id = UUID_TO_BIN('{d2.DocumentoPorCobrarId}')");
        return new Mundo(
            e,
            await EscenarioCatalogo.UsuarioAsync(e, "rep-pagar", "rep.pagar.consultar"),
            await EscenarioCatalogo.UsuarioAsync(e, "rep-pagar-cobrar", "rep.pagar.consultar", "rep.caja.consultar"),
            await EscenarioCatalogo.UsuarioAsync(e, "rep-nada", "rep.caja.consultar", "rep.compras.consultar"));
    }

    [Fact(Timeout = 280_000)]
    public async Task CP_REP_57_por_pagar_separa_vencido_y_por_vencer_y_deja_el_saldo_a_favor_aparte()
    {
        using var w = await MundoAsync();
        var r = await w.E.ObtenerAsync("/api/v1/rep/por-pagar", w.Lector);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var f = Assert.Single(r.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal("Proveedor Ficticio Reportes", f.GetProperty("proveedor").GetString());
        Assert.Equal(7, f.GetProperty("documentos").GetInt32());   // A9, emitido después del corte de otros reportes, es un documento abierto hoy
        Assert.Equal(2952.95m, D(f, "saldo"));
        Assert.Equal(1201.20m, D(f, "porVencer"));      // A1, A2 y A9
        Assert.Equal(1751.75m, D(f, "vencido"));
        Assert.Equal(78, f.GetProperty("diasMaximo").GetInt32());
        Assert.Equal(33.33m, D(f, "saldoAFavor"));
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal(2952.95m, D(t, "saldo"));
        Assert.Equal(1751.75m, D(t, "vencido"));
        Assert.Equal(1, t.GetProperty("proveedores").GetInt32());
        Assert.Equal(2952.95m, await w.E.ConsultarEscalarAsync<decimal>($"SELECT SUM(saldo) FROM fin_documento_pagar WHERE sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') AND estado = 'abierto'"));
    }

    [Fact(Timeout = 280_000)]
    public async Task CP_REP_57_antiguedad_por_pagar_cae_en_los_rangos_configurados_y_cuadra_con_por_pagar()
    {
        using var w = await MundoAsync();
        await ParametroAsync(w.E, "1-10,11-30");
        var r = await w.E.ObtenerAsync("/api/v1/rep/antiguedad", w.Lector);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var f = Assert.Single(r.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(300.30m, D(f, "porVencer"));
        Assert.Equal(650.65m, D(f, "rango1"));
        Assert.Equal(500.50m, D(f, "rango2"));
        Assert.Equal(600.60m, D(f, "fueraDeRango"));
        Assert.Equal(2052.05m, D(f, "saldo"));
        Assert.Equal(["tercero", "porVencer", "rango1", "rango2", "fueraDeRango", "saldo"], r.Cuerpo.GetProperty("columnas").EnumerateArray().Select(c => c.GetProperty("clave").GetString()!));
        Assert.Equal(["Proveedor", "Por vencer", "1 a 10 días", "11 a 30 días", "Vencido fuera de rangos", "Saldo"], r.Cuerpo.GetProperty("columnas").EnumerateArray().Select(c => c.GetProperty("titulo").GetString()!));
        var t = r.Cuerpo.GetProperty("totales");
        Assert.Equal(650.65m, D(t, "rango1"));
        Assert.Equal(2052.05m, D(t, "saldo"));

        // Con corte al 15 mar los días de vencido se cuentan a esa fecha y A9 (emitido el 25) no entra; el saldo de cada documento es el vigente.
        var corte = await w.E.ObtenerAsync("/api/v1/rep/antiguedad?corte=2026-03-15", w.Lector);
        Assert.True(corte.Estado == HttpStatusCode.OK, corte.Texto);
        var c = Assert.Single(corte.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(600.60m, D(c, "porVencer"));    // A1, A2 y A3 vencen el 15 o después
        Assert.Equal(0m, D(c, "rango2"));
        Assert.Equal(850.85m, D(c, "rango1"));       // A4 (5 días) 350.35 + A5 (6 días) 500.50
        Assert.Equal(600.60m, D(c, "fueraDeRango"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await w.E.ObtenerAsync("/api/v1/rep/antiguedad?corte=2026-03-21", w.Lector)).Estado);
    }

    [Fact(Timeout = 280_000)]
    public async Task CP_REP_57_antiguedad_por_cobrar_exige_rep_caja_consultar_ademas_de_rep_pagar_consultar()
    {
        using var w = await MundoAsync();
        await ParametroAsync(w.E, "1-10,11-30");
        var sin = await w.E.ObtenerAsync("/api/v1/rep/antiguedad?tipo=cobrar", w.Lector);
        Assert.Equal(HttpStatusCode.Forbidden, sin.Estado);
        var r = await w.E.ObtenerAsync("/api/v1/rep/antiguedad?tipo=cobrar", w.LectorCobrar);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var f = Assert.Single(r.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal("Cliente Ficticio Reportes", f.GetProperty("tercero").GetString());
        Assert.Equal(100.01m, D(f, "rango1"));
        Assert.Equal(200.02m, D(f, "fueraDeRango"));
        Assert.Equal(300.03m, D(f, "saldo"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await w.E.ObtenerAsync("/api/v1/rep/antiguedad?tipo=otro", w.LectorCobrar)).Estado);
    }

    [Fact(Timeout = 280_000)]
    public async Task BR_REP_001_sin_rangos_validos_la_antiguedad_es_422_y_no_inventa_ninguno()
    {
        using var w = await MundoAsync();
        foreach (var valor in new string?[] { null, "", "abc", "1-10,5-20", "1-10,10-20", "1-30,40-60", "1-10,12+", "10-1", "0-5", "1-10,11+,31-40", "1-2,3-4,5-6,7-8,9-10,11-12,13-14,15-16,17-18" })
        {
            await ParametroAsync(w.E, valor);
            var r = await w.E.ObtenerAsync("/api/v1/rep/antiguedad", w.Lector);
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, $"{valor}: {r.Texto}");
            Assert.Equal("rep.antiguedad.sin_rangos", r.Propiedad("codigo"));
        }

        // Contiguos (cada rango empieza en el fin anterior + 1) y el último abierto son válidos; el primero puede empezar después de 1.
        foreach (var valido in new[] { "1-10,11-30", "5-10,11-20,21+" })
        {
            await ParametroAsync(w.E, valido);
            var ok = await w.E.ObtenerAsync("/api/v1/rep/antiguedad", w.Lector);
            Assert.True(ok.Estado == HttpStatusCode.OK, $"{valido}: {ok.Texto}");
        }

        await ParametroAsync(w.E, "1-30,31+");
        var abierto = await w.E.ObtenerAsync("/api/v1/rep/antiguedad", w.Lector);
        Assert.True(abierto.Estado == HttpStatusCode.OK, abierto.Texto);
        var f = Assert.Single(abierto.Cuerpo.GetProperty("datos").EnumerateArray());
        Assert.Equal(1151.15m, D(f, "rango1"));
        Assert.Equal(600.60m, D(f, "rango2"));
        Assert.Equal(0m, D(f, "fueraDeRango"));
    }

    [Fact(Timeout = 280_000)]
    public async Task BR_REP_001_el_parametro_de_rangos_viene_definido_sin_valor_y_se_configura_por_la_api()
    {
        using var w = await MundoAsync();
        var admin = await EscenarioCatalogo.UsuarioAsync(w.E, "rep-config", "core.parametro.editar", "rep.pagar.consultar");
        var lista = await w.E.ObtenerAsync("/api/v1/core/parametros?modulo=rep", admin);
        Assert.True(lista.Estado == HttpStatusCode.OK, lista.Texto);
        var p = Assert.Single(lista.Cuerpo.GetProperty("datos").EnumerateArray(), x => x.GetProperty("codigo").GetString() == "rep.antiguedad.rangos");
        Assert.Equal("texto", p.GetProperty("tipo").GetString());
        Assert.Equal("", p.GetProperty("valorPorOmision").GetString());
        var antes = await w.E.ObtenerAsync("/api/v1/rep/antiguedad", admin);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, antes.Estado);

        var put = await w.E.ReemplazarAsync("/api/v1/core/parametros/rep.antiguedad.rangos", admin, new { nivel = "empresa", valor = "1-10,11-30" });
        Assert.True(put.Estado == HttpStatusCode.OK, put.Texto);

        var r = await w.E.ObtenerAsync("/api/v1/rep/antiguedad", admin);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(650.65m, D(Assert.Single(r.Cuerpo.GetProperty("datos").EnumerateArray()), "rango1"));
    }

    [Fact(Timeout = 280_000)]
    public async Task BR_CORE_003_sin_rep_pagar_consultar_los_reportes_son_403_y_no_aparecen_en_la_lista()
    {
        using var w = await MundoAsync();
        await ParametroAsync(w.E, "1-10");
        foreach (var reporte in new[] { "por-pagar", "antiguedad" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await w.E.ObtenerAsync($"/api/v1/rep/{reporte}", w.SinPermiso)).Estado);
        }

        var lista = await w.E.ObtenerAsync("/api/v1/rep", w.SinPermiso);
        Assert.DoesNotContain(lista.Cuerpo.GetProperty("datos").EnumerateArray(), x => x.GetProperty("grupo").GetString() == "Por pagar");
        var con = await w.E.ObtenerAsync("/api/v1/rep", w.Lector);
        Assert.Equal(["antiguedad", "por-pagar"], con.Cuerpo.GetProperty("datos").EnumerateArray().Where(x => x.GetProperty("grupo").GetString() == "Por pagar").Select(x => x.GetProperty("reporte").GetString()!).Order(StringComparer.Ordinal));
    }
}
