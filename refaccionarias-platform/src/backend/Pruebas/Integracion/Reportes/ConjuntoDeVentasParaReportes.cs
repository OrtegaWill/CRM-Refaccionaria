using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// El conjunto de datos de los reportes (IT-056, SPEC-REP-001 §2.6), construido solo por la API y los casos de uso, nunca por SQL. Las partes 2 y 3 lo amplían (caja, inventario, márgenes).
/// Zona de la empresa: America/Mexico_City (UTC-6 en estas fechas). Productos con precio que incluye IVA 16 % y divide exacto: P1 69.60 (base 60, IVA 9.60), P2 127.60 (base 110, IVA 17.60),
/// P3 40.60 (base 35, IVA 5.60). Todo ficticio.
///
/// Día 30 nov (local; el reloj del escenario arranca el 30 nov a las 12:00 UTC y los precios rigen desde entonces): venta A, 23:59 locales (05:59 UTC del 1 dic): 2 x P1 = 139.20.
/// Día 1 dic: B 00:01 locales: 1 x P2 + 3 x P3 = 249.40; C: 5 x P3 = 203.00, cancelada ese mismo día; D: 4 x P1 = 278.40; E: 3 x P2 = 382.80.
/// Día 2 dic: se cancela D (278.40) y se devuelve 1 x P2 de E (127.60). Día 3 dic: otra devolución de 1 x P2 de E (127.60) y el vendedor propio vende F: 1 x P3 = 40.60.
/// Totales esperados (escritos a mano): ventas 1,293.40; canceladas 481.40; devueltas 255.20; neta 556.80; impuestos 71.20 + 5.60 = 76.80; neta sin impuesto 480.00.
/// </summary>
internal sealed record ConjuntoDeVentas(MundoDeCorrecciones M, string Reportero, string Vendedor, string P1, string P2, string P3, string DocE)
{
    public EscenarioDeSesion E => M.E;

    public static async Task<ConjuntoDeVentas> CrearAsync(MySqlDesechable mysql, string migraciones, Action? antesDeCerrarElDia1 = null)
    {
        var m = await EscenarioCorrecciones.CrearAsync(mysql, migraciones);
        var e = m.E;
        await e.EjecutarAsync("UPDATE core_empresa SET zona_horaria = 'America/Mexico_City'");
        await e.ParametroAsync(m.T.Admin, "ven.cancelacion_dias", "sucursal", "5");
        await e.ParametroAsync(m.T.Admin, "ven.devolucion_dias", "sucursal", "14");
        var p1 = await e.ProductoAsync(m.T, "R-P1", 69.60m, existencia: 100m);
        var p2 = await e.ProductoAsync(m.T, "R-P2", 127.60m, existencia: 100m);
        var p3 = await e.ProductoAsync(m.T, "R-P3", 40.60m, existencia: 100m);
        var reportero = await EscenarioCatalogo.UsuarioAsync(e, "reportero", ["rep.ventas.consultar"]);
        var vendedor = await EscenarioCatalogo.UsuarioAsync(e, "vendedor-propio", [.. EscenarioVentas.Todos, "rep.ventas.consultar_propias"]);

        // Día 29 de noviembre, 23:59 locales.
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 5, 59, 0, TimeSpan.Zero);
        _ = await m.VenderAsync([new LineaDePrueba(p1, 2)]);
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 6, 1, 0, TimeSpan.Zero);
        _ = await m.VenderAsync([new LineaDePrueba(p2, 1), new LineaDePrueba(p3, 3)]);
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var c = await m.VenderAsync([new LineaDePrueba(p3, 5)]);
        var d = await m.VenderAsync([new LineaDePrueba(p1, 4)]);
        var eDoc = await m.VenderAsync([new LineaDePrueba(p2, 3)]);
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 14, 0, 0, TimeSpan.Zero);
        var cancelada = await m.CancelarAutorizadaAsync(c);
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);

        antesDeCerrarElDia1?.Invoke();
        var conjunto = new ConjuntoDeVentas(m, reportero, vendedor, p1, p2, p3, eDoc);
        await conjunto.CorregirDia1Async(d);
        return conjunto;
    }

    private async Task CorregirDia1Async(string d)
    {
        E.Reloj.Ahora = new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero);
        var cancelada = await M.CancelarAutorizadaAsync(d);
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);
        var lineaE = await E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{DocE}')");
        var devuelta = await M.DevolverAutorizadaAsync(DocE, [EscenarioCorrecciones.Linea(lineaE, 1)], "reembolso");
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        E.Reloj.Ahora = new DateTimeOffset(2026, 12, 3, 15, 0, 0, TimeSpan.Zero);
        devuelta = await M.DevolverAutorizadaAsync(DocE, [EscenarioCorrecciones.Linea(lineaE, 1)], "reembolso");
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        var f = await E.CalcularYVenderAsync(Vendedor, EscenarioVentas.NuevoId(), [new LineaDePrueba(P3, 1)]);
        Assert.True(f.Estado == HttpStatusCode.Created, f.Texto);
    }

    public Task<RespuestaHttp> ConsultarAsync(string reporte, string desde, string hasta, string? token = null, string consulta = "") =>
        E.ObtenerAsync($"/api/v1/rep/{reporte}?desde={desde}&hasta={hasta}{consulta}", token ?? Reportero);
}
