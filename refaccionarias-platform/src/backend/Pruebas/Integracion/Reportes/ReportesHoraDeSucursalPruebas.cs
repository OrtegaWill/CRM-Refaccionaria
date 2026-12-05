using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Reportes.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-344, SPEC-REP-001 §6.1 punto 4 («las fechas, en hora local de la sucursal»): un reporte «al momento» no lleva periodo y aun así su archivo va en la hora de la sucursal, con la fecha local en el nombre.
/// Zona America/Mexico_City (UTC-6); la venta es a las 05:59 UTC del 1 dic (23:59 del 30 nov locales) y se exporta a las 02:00 UTC del 4 dic (20:00 del 3 dic locales).
/// </summary>
public sealed class ReportesHoraDeSucursalPruebas(MySqlDesechable mysql) : PruebaDeExportacion(mysql, "3600")
{
    private const string Zona = "America/Mexico_City";
    private const string Ruta = "/api/v1/rep/sin-movimiento";

    [Fact(Timeout = 300_000)]
    public async Task AC_REP_001_un_reporte_al_momento_se_exporta_en_la_hora_y_el_dia_de_la_sucursal_en_linea_y_en_segundo_plano()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        await e.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = '{Zona}'");
        var producto = await e.ProductoAsync(m.T, "HORA-A", 127.60m, existencia: 100m, costo: 12.3456m);
        var lector = await EscenarioCatalogo.UsuarioAsync(e, "hora-inv", "rep.inventario.consultar", "cat.costo.consultar");
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 5, 59, 0, TimeSpan.Zero);
        _ = await m.VenderAsync([new LineaDePrueba(producto, 2)]);
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 4, 2, 0, 0, TimeSpan.Zero);

        var pantalla = await e.ObtenerAsync($"{Ruta}?dias=1&tamano=200", lector);
        Assert.True(pantalla.Estado == HttpStatusCode.OK, pantalla.Texto);
        var lista = await e.ObtenerAsync("/api/v1/rep", lector);
        var totales = lista.Cuerpo.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("reporte").GetString() == "sin-movimiento").GetProperty("totales").EnumerateArray()
            .ToDictionary(t => t.GetProperty("clave").GetString()!, t => (t.GetProperty("titulo").GetString()!, t.GetProperty("tipo").GetString()!));

        var hoja = await e.ObtenerAsync($"{Ruta}?dias=1&formato=xlsx", lector);
        Assert.True(hoja.Estado == HttpStatusCode.OK, hoja.Texto);
        AssertHoja(await hoja.Original.Content.ReadAsByteArrayAsync(), pantalla.Cuerpo, totales);
        Assert.Equal("sin-movimiento_S1_2026-12-03.xlsx", hoja.Original.Content.Headers.ContentDisposition?.FileName);

        var pdf = await e.ObtenerAsync($"{Ruta}?dias=1&formato=pdf", lector);
        Assert.True(pdf.Estado == HttpStatusCode.OK, pdf.Texto);
        Assert.Equal("sin-movimiento_S1_2026-12-03.pdf", pdf.Original.Content.Headers.ContentDisposition?.FileName);
        var bytes = await pdf.Original.Content.ReadAsByteArrayAsync();
        var titulo = lista.Cuerpo.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("reporte").GetString() == "sin-movimiento").GetProperty("titulo").GetString()!;
        ArchivosDeReporte.AssertPdfDiceLoDelJson(bytes, pantalla.Cuerpo, totales, titulo, Zona);
        var texto = ArchivosDeReporte.TextoDelPdf(bytes);
        Assert.True(ArchivosDeReporte.PdfContiene(texto, "el 2026-12-03 20:00 (America/Mexico_City)"), texto);
        Assert.True(ArchivosDeReporte.PdfContiene(texto, "2026-11-30 23:59:00"), texto);

        // En segundo plano, sin sesión: la zona sale de la empresa y sucursal de la exportación guardada.
        await e.EjecutarAsync("UPDATE core_parametro_definicion SET minimo = 0 WHERE codigo = 'rep.filas_en_linea'");
        await e.ParametroAsync(await e.AdminAsync("hora-admin"), "rep.filas_en_linea", "empresa", 0);
        var encolada = await e.ObtenerAsync($"{Ruta}?dias=1&formato=xlsx", lector);
        Assert.True(encolada.Estado == HttpStatusCode.Accepted, encolada.Texto);
        var id = encolada.Cuerpo.GetProperty("exportacionId").GetString();
        Assert.True(await e.EnOperacionAsync(s => s.GetRequiredService<ProcesarExportaciones>().ProcesarSiguienteAsync(CancellationToken.None)));
        var archivo = await e.ObtenerAsync($"/api/v1/rep/exportaciones/{id}/archivo", lector);
        Assert.True(archivo.Estado == HttpStatusCode.OK, archivo.Texto);
        Assert.Equal("sin-movimiento_S1_2026-12-03.xlsx", archivo.Original.Content.Headers.ContentDisposition?.FileName);
        AssertHoja(await archivo.Original.Content.ReadAsByteArrayAsync(), pantalla.Cuerpo, totales);
    }

    private static void AssertHoja(byte[] xlsx, JsonElement pantalla, IReadOnlyDictionary<string, (string Titulo, string Tipo)> totales)
    {
        var hoja = ArchivosDeReporte.Hojas(xlsx)[0];
        Assert.Equal("Periodo: Al momento", hoja.Texto(3, 0));
        Assert.EndsWith("el 2026-12-03 20:00 (America/Mexico_City)", hoja.Texto(5, 0), StringComparison.Ordinal);
        var columna = pantalla.GetProperty("columnas").EnumerateArray().Select(c => c.GetProperty("clave").GetString()).ToList().IndexOf("ultimaSalida");
        var celda = hoja.Fila(ArchivosDeReporte.PrimeraFilaDeDatos)[columna];
        Assert.Equal("2026-11-30 23:59:00", DateTime.FromOADate(double.Parse(celda.Valor!, CultureInfo.InvariantCulture)).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        ArchivosDeReporte.AssertHojaIgualAlJson(xlsx, pantalla, totales, "sin-movimiento", Zona);
    }
}
