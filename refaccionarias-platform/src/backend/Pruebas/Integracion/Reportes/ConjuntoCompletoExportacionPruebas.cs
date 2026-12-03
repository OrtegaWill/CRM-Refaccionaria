using System.Net;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

public sealed partial class ConjuntoCompletoDeCajaCarteraEInventarioPruebas
{
    /// <summary>
    /// IT-056 parte 4, I14 (SPEC-REP-001 §6.1 punto 4): la exportación de un reporte de inventario (existencias, con costo), uno de caja (cobros) y uno de cartera dice lo mismo que el JSON de la pantalla
    /// sobre el conjunto completo; la hoja se abre de verdad y el PDF se lee por su texto.
    /// </summary>
    [Fact(Timeout = 600_000)]
    public async Task AC_IT056_8_I14_la_exportacion_de_inventario_caja_y_cartera_dice_lo_mismo_que_la_pantalla()
    {
        var w = await MundoAsync();
        using var escenario = w.E;
        var lista = await w.E.ObtenerAsync("/api/v1/rep", w.Auditor);
        (string Reporte, bool PorPeriodo)[] casos = [("existencias", false), ("cobros", true), ("cartera", false)];
        foreach (var (reporte, porPeriodo) in casos)
        {
            var definicion = lista.Cuerpo.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("reporte").GetString() == reporte);
            var titulo = definicion.GetProperty("titulo").GetString()!;
            var totales = definicion.GetProperty("totales").EnumerateArray().ToDictionary(t => t.GetProperty("clave").GetString()!, t => (t.GetProperty("titulo").GetString()!, t.GetProperty("tipo").GetString()!));
            var json = porPeriodo ? await w.VerAsync(reporte, w.Auditor, "&tamano=200") : await w.VerAhoraAsync(reporte, w.Auditor, "&tamano=200");
            Assert.True(json.Estado == HttpStatusCode.OK, json.Texto);
            Assert.NotEmpty(json.Cuerpo.GetProperty("datos").EnumerateArray());   // un archivo vacío no probaría nada

            foreach (var formato in new[] { "xlsx", "pdf" })
            {
                var consulta = porPeriodo ? $"desde={w.Hoy}&hasta={w.Hoy}&formato={formato}" : $"formato={formato}";
                var r = await w.E.ObtenerAsync($"/api/v1/rep/{reporte}?{consulta}", w.Auditor);
                Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
                var bytes = await r.Original.Content.ReadAsByteArrayAsync();
                if (formato == "xlsx")
                {
                    Assert.Empty(ArchivosDeReporte.ErroresDeFormato(bytes));
                    ArchivosDeReporte.AssertSinFormulasNiVinculosNiMacros(bytes);
                    ArchivosDeReporte.AssertHojaIgualAlJson(bytes, json.Cuerpo, totales, reporte);
                }
                else
                {
                    ArchivosDeReporte.AssertPdfDiceLoDelJson(bytes, json.Cuerpo, totales, titulo);
                }
            }
        }
    }
}
