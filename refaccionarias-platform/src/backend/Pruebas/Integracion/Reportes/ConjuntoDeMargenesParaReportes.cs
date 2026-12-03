using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// Conjunto de datos de márgenes y excepciones (IT-056 parte 3, SPEC-REP-001 §2.5), armado solo por la API. Precios con IVA 16 % que dividen exacto. Todo ficticio.
/// Productos (precio, base, costo de la salida): PA 116.00, 100, 41.2345; PB 58.00, 50, 12.50; PM 232.00, 200, 90.50 (margen mínimo 60 %); SR servicio 58.00, 50, sin costo.
/// S1: 3 x PA + 2 x PB + 1 x SR = 522.00. S2: 2 x PA = 232.00, cancelada. S3: 1 x PM = 232.00, con autorización de margen. Se devuelve 1 x PA (vendible) y 1 x PB (no reingresa) de S1.
/// Después una compra de PA a 80.00 sube su costo promedio de hoy: el margen usa el de la salida. S4, del vendedor propio: 1 x PB = 58.00.
/// A mano: PA base 500 - 200 - 100 = 200, costo (3 + 2 - 2 - 1) x 41.2345 = 82.469 (82.47); PB base 100 - 50 + 50 (S4) = 100, costo 25.00 (la pieza que no reingresa conserva su costo) + 12.50 = 37.50; PM 200 y 90.50; SR 50 sin costo.
/// Total: venta sin impuesto 550.00, sin costo 50.00, costo 210.469 (210.47), margen 500.00 - 210.47 = 289.53 (57.91 %). Documentos: 522 + 232 - 232 + 232 - 174 + 58 = 638 con IVA 88 = 550.
/// </summary>
internal sealed record ConjuntoDeMargenes(MundoDeCorrecciones M, string Pa, string Pb, string Pm, string Sr, string S1, string S3, string Margen, string SinCosto, string SinMargen, string Vendedor)
{
    public EscenarioDeSesion E => M.E;

    public static async Task<ConjuntoDeMargenes> CrearAsync(MySqlDesechable mysql, string migraciones)
    {
        var m = await EscenarioCorrecciones.CrearAsync(mysql, migraciones);
        var e = m.E;
        await e.EjecutarAsync("UPDATE core_empresa SET zona_horaria = 'America/Mexico_City'");
        await e.ParametroAsync(m.T.Admin, "ven.cancelacion_dias", "sucursal", "5");
        await e.ParametroAsync(m.T.Admin, "ven.devolucion_dias", "sucursal", "14");
        var pa = await e.ProductoAsync(m.T, "M-PA", 116m, existencia: 100m, costo: 41.2345m);
        var pb = await e.ProductoAsync(m.T, "M-PB", 58m, existencia: 100m, costo: 12.5m);
        var pm = await e.ProductoAsync(m.T, "M-PM", 232m, existencia: 100m, costo: 90.5m);
        var sr = await e.ProductoAsync(m.T, "M-SR", 58m, tipo: "servicio");
        var margen = await EscenarioCatalogo.UsuarioAsync(e, "con-margen", ["rep.margen.consultar", "cat.costo.consultar", "rep.ventas.consultar", "core.bitacora.consultar", "ven.margen.autorizar"]);
        var sinCosto = await EscenarioCatalogo.UsuarioAsync(e, "sin-costo", ["rep.margen.consultar", "rep.ventas.consultar", "core.bitacora.consultar"]);
        var sinMargen = await EscenarioCatalogo.UsuarioAsync(e, "sin-margen", ["cat.costo.consultar", "rep.ventas.consultar"]);
        var vendedor = await EscenarioCatalogo.UsuarioAsync(e, "vendedor-propio", [.. EscenarioVentas.Todos, "rep.ventas.consultar_propias"]);
        var minimo = await e.ReemplazarAsync("/api/v1/cat/margenes-minimos", m.T.Admin, new { conceptoId = pm, porcentaje = 60 });
        Assert.True(minimo.Estado == HttpStatusCode.OK, minimo.Texto);

        e.Reloj.Ahora = new DateTimeOffset(2026, 11, 30, 18, 0, 0, TimeSpan.Zero);
        var s1 = await m.VenderAsync([new LineaDePrueba(pa, 3), new LineaDePrueba(pb, 2), new LineaDePrueba(sr, 1)]);
        var s2 = await m.VenderAsync([new LineaDePrueba(pa, 2)]);
        var s3 = await VenderBajoMargenAsync(m, pm);
        var cancelada = await m.CancelarAutorizadaAsync(s2);
        Assert.True(cancelada.Estado == HttpStatusCode.OK, cancelada.Texto);
        var lineaPa = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{s1}') AND concepto_id = UUID_TO_BIN('{pa}')");
        var lineaPb = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{s1}') AND concepto_id = UUID_TO_BIN('{pb}')");
        var devuelta = await m.DevolverAutorizadaAsync(s1, [EscenarioCorrecciones.Linea(lineaPa, 1), EscenarioCorrecciones.Linea(lineaPb, 1, "noReingresa")], "reembolso");
        Assert.True(devuelta.Estado == HttpStatusCode.Created, devuelta.Texto);
        var compra = await e.EntradaAsync(m.T.Admin, pa, m.T.Almacen, 10m, 80m);
        Assert.True(compra.EsCorrecto, compra.Error?.Mensaje);
        var f = await e.CalcularYVenderAsync(vendedor, EscenarioVentas.NuevoId(), [new LineaDePrueba(pb, 1)]);
        Assert.True(f.Estado == HttpStatusCode.Created, f.Texto);
        return new ConjuntoDeMargenes(m, pa, pb, pm, sr, s1, s3, margen, sinCosto, sinMargen, vendedor);
    }

    /// <summary>Vende 1 x PM (54.75 % de margen contra el mínimo de 60 %): la venta pide la autorización de margen y se confirma con ella.</summary>
    private static async Task<string> VenderBajoMargenAsync(MundoDeCorrecciones m, string pm)
    {
        var id = EscenarioVentas.NuevoId();
        LineaDePrueba[] lineas = [new(pm, 1)];
        var pedida = await m.E.VenderAsync(m.Cajero, id, lineas, 232m);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;
        await m.E.AprobarAsync(m.T, solicitud);
        var r = await m.E.VenderAsync(m.Cajero, id, lineas, 232m, autorizacionId: solicitud);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    public Task<RespuestaHttp> ConsultarAsync(string reporte, string token, string consulta = "", string desde = "2026-11-29", string hasta = "2026-12-01") =>
        E.ObtenerAsync($"/api/v1/rep/{reporte}?desde={desde}&hasta={hasta}{consulta}", token);
}
