using System.Net;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// IT-750 (DEC-296 punto 1; SPEC-VEN-004 §5, BR-VEN-007): la descripción de cada concepto lleva la unidad del documento al que pertenece, sin atributos ni nodos nuevos del SAT.
/// Formato literal de P2 escrito aquí (L4). Datos inventados; nada se timbra de verdad.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class DetalleDeUnidadEnConceptosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Consolidado = "/api/v1/fis/comprobantes/consolidado";
    private const string Revisar = "/api/v1/fis/comprobantes/revisar";

    private sealed record Mundo(MundoDeTimbrado M, string U1, string U2) : IDisposable
    {
        public void Dispose() => M.Dispose();
    }

    private async Task<Mundo> MundoAsync()
    {
        var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, s => s.AddSingleton<IPagosRecibidosDeDocumento, PagosEnEfectivo>());
        var quien = await m.E.UsuarioConLimitesAsync("unidades750", ["ter.unidad.administrar", "ter.tercero.consultar"]);
        var (_, u1) = await m.E.TipoYUnidadAsync(quien, m.Cliente, "ECO-750A");
        var (_, u2) = await m.E.TipoYUnidadAsync(quien, m.Cliente, "ECO-750B");
        await m.E.EjecutarAsync($"UPDATE ter_unidad SET descripcion = 'Tracto azul' WHERE id = UUID_TO_BIN('{u2}')");
        return new Mundo(m, u1, u2);
    }

    /// <summary>Vende una pieza (con la unidad, si viene) y la cobra completa.</summary>
    private static async Task<string> VentaAsync(Mundo w, string? unidad)
    {
        var e = w.M.E;
        var id = EscenarioVentas.NuevoId();
        var linea = new LineaDePrueba(w.M.Producto, 1m, LineaId: id);
        var calculo = await e.CalcularAsync(w.M.T.Admin, [linea], w.M.Cliente);
        Assert.True(calculo.Estado == HttpStatusCode.OK, calculo.Texto);
        var total = calculo.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal();
        var r = await e.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/documentos", w.M.T.Admin,
            new { documentoId = id, clienteId = w.M.Cliente, unidadId = unidad, lineas = new[] { linea.Cuerpo }, totalEsperado = total, aCredito = false }, null);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var pago = await e.EnProcesoAsync(w.M.T.Admin, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(Guid.Parse(id), Guid.CreateVersion7(), total, CancellationToken.None));
        Assert.True(pago.EsCorrecto, pago.Error?.Codigo);
        return id;
    }

    private static Task<string> NombreDeLaLineaAsync(Mundo w, string documento) =>
        w.M.E.ConsultarEscalarAsync<string>($"SELECT descripcion FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{documento}')");

    private static Task<string> DescripcionDelConceptoAsync(Mundo w, string documento) =>
        w.M.E.ConsultarEscalarAsync<string>($"SELECT descripcion FROM fis_comprobante_concepto WHERE documento_id = UUID_TO_BIN('{documento}')");

    private static async Task<Guid> ConsolidarAsync(Mundo w, params string[] documentos)
    {
        var id = Guid.CreateVersion7();
        var r = await w.M.E.ConClaveAsync(
            HttpMethod.Post, Consolidado, w.M.F.Admin,
            new { comprobanteId = id, clienteId = w.M.Cliente, documentoIds = documentos, usoCfdi = "G03", formaPago = "01" }, Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return id;
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_007_la_factura_individual_trae_la_unidad_del_documento_y_sin_unidad_queda_como_hoy()
    {
        using var w = await MundoAsync();
        var conUnidad = await VentaAsync(w, w.U1);
        var sinUnidad = await VentaAsync(w, null);

        Assert.True((await w.M.FacturarAsync(conUnidad)).Estado == HttpStatusCode.Created);
        Assert.True((await w.M.FacturarAsync(sinUnidad)).Estado == HttpStatusCode.Created);

        var nombre = await NombreDeLaLineaAsync(w, conUnidad);
        Assert.Equal(nombre + " — Unidad: ECO-750A, Unidad de prueba", await DescripcionDelConceptoAsync(w, conUnidad));
        Assert.Equal(await NombreDeLaLineaAsync(w, sinUnidad), await DescripcionDelConceptoAsync(w, sinUnidad));
        Assert.DoesNotContain("Unidad:", await DescripcionDelConceptoAsync(w, sinUnidad), StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_007_el_consolidado_lleva_en_cada_concepto_la_unidad_de_su_documento_y_los_totales_no_cambian()
    {
        using var w = await MundoAsync();
        var d1 = await VentaAsync(w, w.U1);
        var d2 = await VentaAsync(w, w.U2);
        var d3 = await VentaAsync(w, null);

        var id = await ConsolidarAsync(w, d1, d2, d3);

        var nombre = await NombreDeLaLineaAsync(w, d1);
        Assert.Equal(nombre + " — Unidad: ECO-750A, Unidad de prueba", await DescripcionDelConceptoAsync(w, d1));
        Assert.Equal(nombre + " — Unidad: ECO-750B, Tracto azul", await DescripcionDelConceptoAsync(w, d2));
        Assert.Equal(nombre, await DescripcionDelConceptoAsync(w, d3));
        Assert.Equal(348.00m, await w.M.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(300.00m, await w.M.E.ConsultarEscalarAsync<decimal>($"SELECT subtotal FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        Assert.Equal("timbrado", await w.M.EstadoAsync(id));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_007_la_vista_previa_y_el_comprobante_emitido_dan_el_mismo_texto()
    {
        using var w = await MundoAsync();
        var d = await VentaAsync(w, w.U1);

        var previa = await w.M.E.PublicarAsync(Revisar, w.M.F.Admin, new { documentoId = d, usoCfdi = "G03", formaPago = "01" });
        Assert.True(previa.Estado == HttpStatusCode.OK, previa.Texto);
        var textoPrevio = previa.Cuerpo.GetProperty("conceptos")[0].GetProperty("descripcion").GetString();
        Assert.True((await w.M.FacturarAsync(d)).Estado == HttpStatusCode.Created);

        Assert.Equal(await NombreDeLaLineaAsync(w, d) + " — Unidad: ECO-750A, Unidad de prueba", textoPrevio);
        Assert.Equal(textoPrevio, await DescripcionDelConceptoAsync(w, d));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_007_si_la_unidad_cambia_en_TER_despues_de_vender_la_factura_trae_la_copia_del_documento()
    {
        using var w = await MundoAsync();
        var d = await VentaAsync(w, w.U1);
        await w.M.E.EjecutarAsync($"UPDATE ter_unidad SET identificador = 'OTRA-750', descripcion = 'Descripcion cambiada' WHERE id = UUID_TO_BIN('{w.U1}')");

        Assert.True((await w.M.FacturarAsync(d)).Estado == HttpStatusCode.Created);

        var texto = await DescripcionDelConceptoAsync(w, d);
        Assert.EndsWith("— Unidad: ECO-750A, Unidad de prueba", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("OTRA-750", texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIS_001_la_factura_global_de_ventas_con_unidad_no_lleva_texto_de_unidad()
    {
        using var w = await MundoAsync();
        var quien = await EscenarioFiscal.UsuarioAsync(w.M.E, "global750", "fis.global.emitir", "fis.comprobante.consultar");
        var serie = await w.M.E.PublicarAsync("/api/v1/core/series", w.M.T.Admin, new { tipoDocumento = "fis.global", prefijo = "S1G-", siguiente = 1, longitud = 6 });
        Assert.True(serie.Estado == HttpStatusCode.Created, serie.Texto);
        await w.M.E.ParametroAsync(w.M.T.Admin, "fis.global_periodicidad", "empresa", "diaria");
        _ = await VentaAsync(w, w.U1);
        _ = await VentaAsync(w, w.U2);
        w.M.E.Reloj.Avanzar(TimeSpan.FromHours(19));

        var r = await w.M.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/fis/globales", quien, new { globalId = Guid.CreateVersion7(), desde = "2026-11-30", hasta = "2026-11-30", totalEsperado = 232.00m, documentosEsperados = 2 }, Guid.NewGuid().ToString());

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.True(await w.M.E.ContarAsync("fis_comprobante_concepto") > 0);
        Assert.Equal(0, await w.M.E.ContarAsync("fis_comprobante_concepto", "descripcion LIKE '%Unidad:%' OR descripcion LIKE '%ECO-750%'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIS_001_el_xml_con_unidad_no_tiene_atributos_ni_nodos_nuevos_respecto_del_de_un_documento_sin_unidad()
    {
        using var w = await MundoAsync();
        var conUnidad = await VentaAsync(w, w.U1);
        var sinUnidad = await VentaAsync(w, null);
        var a = Guid.Parse(((await w.M.FacturarAsync(conUnidad)).Cuerpo.GetProperty("id").GetString())!);
        var b = Guid.Parse(((await w.M.FacturarAsync(sinUnidad)).Cuerpo.GetProperty("id").GetString())!);

        var conceptoA = await ConceptoDelXmlAsync(w, a);
        var conceptoB = await ConceptoDelXmlAsync(w, b);

        string[] permitidos = ["Cantidad", "ClaveProdServ", "ClaveUnidad", "Descripcion", "Descuento", "Importe", "NoIdentificacion", "ObjetoImp", "Unidad", "ValorUnitario"];
        var atributosA = conceptoA.Attributes().Select(x => x.Name.LocalName).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(conceptoB.Attributes().Select(x => x.Name.LocalName).Order(StringComparer.Ordinal), atributosA);
        Assert.All(atributosA, x => Assert.Contains(x, permitidos));
        Assert.Equal(conceptoB.Elements().Select(x => x.Name.LocalName), conceptoA.Elements().Select(x => x.Name.LocalName));
        Assert.Contains("— Unidad: ECO-750A", conceptoA.Attribute("Descripcion")!.Value, StringComparison.Ordinal);
    }

    private static async Task<XElement> ConceptoDelXmlAsync(Mundo w, Guid comprobante)
    {
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        var xml = await w.M.E.ConsultarEscalarAsync<byte[]>(
            $"SELECT contenido FROM fis_comprobante_xml WHERE comprobante_id = UUID_TO_BIN('{comprobante}') AND tipo = 'sellado' ORDER BY numero DESC LIMIT 1");
        return XDocument.Parse(System.Text.Encoding.UTF8.GetString(xml)).Descendants().Single(x => x.Name.LocalName == "Concepto");
    }
}
