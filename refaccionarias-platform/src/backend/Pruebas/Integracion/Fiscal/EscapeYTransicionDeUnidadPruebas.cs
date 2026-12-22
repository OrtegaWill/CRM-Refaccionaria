using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Impresion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// IT-760 (menores de IT-750; SPEC-VEN-004 §5, DEC-296 punto 1; BR-VEN-007, BR-FIS-002): el identificador y la descripción de la unidad los capturan personas y pueden traer
/// <c>&amp; &lt; &gt; " '</c>; el XML sigue bien formado, el texto se lee igual que se escribió (sin doble escape) y lo ya sellado antes de que el documento tuviera unidad no se recompone.
/// Literales escritos aquí (L4). Datos inventados; nada se timbra de verdad.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class EscapeYTransicionDeUnidadPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Consolidado = "/api/v1/fis/comprobantes/consolidado";
    private const string Identificador = "A&B <1>";
    private const string DescripcionDeUnidad = "Tracto \"rojo\" O'Neil";

    private sealed record Mundo(MundoDeTimbrado M, string Especial) : IDisposable
    {
        public void Dispose() => M.Dispose();
    }

    private async Task<Mundo> MundoAsync()
    {
        var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, s => s.AddSingleton<IPagosRecibidosDeDocumento, PagosEnEfectivo>());
        var quien = await m.E.UsuarioConLimitesAsync("unidades760", ["ter.unidad.administrar", "ter.tercero.consultar"]);
        var (_, u) = await m.E.TipoYUnidadAsync(quien, m.Cliente, "ECO-760");
        await m.E.EjecutarAsync($"UPDATE ter_unidad SET identificador = '{Sql(Identificador)}', descripcion = '{Sql(DescripcionDeUnidad)}' WHERE id = UUID_TO_BIN('{u}')");
        return new Mundo(m, u);
    }

    private static string Sql(string texto) => texto.Replace("'", "''", StringComparison.Ordinal);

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

    private static async Task<Guid> ComprobanteDeAsync(Mundo w, string documento) =>
        Guid.Parse(await w.M.E.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(comprobante_id) FROM fis_comprobante_documento WHERE documento_venta_id = UUID_TO_BIN('{documento}') LIMIT 1"));

    private static async Task<string> XmlSelladoAsync(Mundo w, Guid comprobante)
    {
        var xml = await w.M.E.ConsultarEscalarAsync<byte[]>(
            $"SELECT contenido FROM fis_comprobante_xml WHERE comprobante_id = UUID_TO_BIN('{comprobante}') AND tipo = 'sellado' ORDER BY numero DESC LIMIT 1");
        return Encoding.UTF8.GetString(xml);
    }

    private static IEnumerable<XElement> Conceptos(string xml) =>
        XDocument.Parse(xml).Descendants().Where(x => x.Name.LocalName == "Concepto");

    private static string DescripcionCruda(string xml) => Regex.Match(xml, "<(?:\\w+:)?Concepto [^>]*?Descripcion=\"([^\"]*)\"").Groups[1].Value;

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_007_una_unidad_con_caracteres_especiales_da_un_XML_bien_formado_y_la_descripcion_se_lee_igual_que_se_escribio()
    {
        using var w = await MundoAsync();
        var d = await VentaAsync(w, w.Especial);
        Assert.True((await w.M.FacturarAsync(d)).Estado == HttpStatusCode.Created);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        var c = await ComprobanteDeAsync(w, d);

        var xml = await XmlSelladoAsync(w, c);

        var nombre = await NombreDeLaLineaAsync(w, d);
        var esperado = nombre + " — Unidad: A&B <1>, Tracto \"rojo\" O'Neil";
        Assert.Equal(esperado, Conceptos(xml).Single().Attribute("Descripcion")!.Value);
        Assert.Equal(esperado, await DescripcionDelConceptoAsync(w, d));
        var cruda = DescripcionCruda(xml);
        Assert.Contains("A&amp;B", cruda, StringComparison.Ordinal);
        Assert.Contains("&lt;1", cruda, StringComparison.Ordinal);
        Assert.Contains("&quot;rojo&quot;", cruda, StringComparison.Ordinal);
        Assert.DoesNotContain("&B", cruda.Replace("&amp;B", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain("<1>", cruda, StringComparison.Ordinal);
        Assert.DoesNotContain("&amp;amp;", cruda, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_007_el_consolidado_con_una_unidad_especial_y_otro_documento_sin_unidad_lleva_el_texto_de_cada_uno_y_los_totales_no_cambian()
    {
        using var w = await MundoAsync();
        var conUnidad = await VentaAsync(w, w.Especial);
        var sinUnidad = await VentaAsync(w, null);
        var id = Guid.CreateVersion7();

        var r = await w.M.E.ConClaveAsync(
            HttpMethod.Post, Consolidado, w.M.F.Admin,
            new { comprobanteId = id, clienteId = w.M.Cliente, documentoIds = new[] { conUnidad, sinUnidad }, usoCfdi = "G03", formaPago = "01" }, Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());

        var nombre = await NombreDeLaLineaAsync(w, conUnidad);
        var descripciones = Conceptos(await XmlSelladoAsync(w, id)).Select(x => x.Attribute("Descripcion")!.Value).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { nombre, nombre + " — Unidad: A&B <1>, Tracto \"rojo\" O'Neil" }.Order(StringComparer.Ordinal), descripciones);
        Assert.Equal(nombre + " — Unidad: A&B <1>, Tracto \"rojo\" O'Neil", await DescripcionDelConceptoAsync(w, conUnidad));
        Assert.Equal(nombre, await DescripcionDelConceptoAsync(w, sinUnidad));
        Assert.Equal(232.00m, await w.M.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(200.00m, await w.M.E.ConsultarEscalarAsync<decimal>($"SELECT subtotal FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal("timbrado", await w.M.EstadoAsync(id));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_FIS_002_lo_ya_sellado_sin_unidad_conserva_su_descripcion_aunque_el_documento_tenga_unidad_despues()
    {
        using var w = await MundoAsync();
        var d = await VentaAsync(w, null);
        Assert.True((await w.M.FacturarAsync(d)).Estado == HttpStatusCode.Created);
        var c = await ComprobanteDeAsync(w, d);
        var xmlAntes = await XmlSelladoAsync(w, c);
        var nombre = await NombreDeLaLineaAsync(w, d);
        Assert.Equal(nombre, await DescripcionDelConceptoAsync(w, d));

        // El documento queda con la copia de la unidad después de facturado (como el que se facturó con la versión anterior).
        await w.M.E.EjecutarAsync(
            $"UPDATE ven_documento SET unidad_id = UUID_TO_BIN('{w.Especial}'), unidad_identificador = '{Sql(Identificador)}', unidad_descripcion = '{Sql(DescripcionDeUnidad)}' WHERE id = UUID_TO_BIN('{d}')");
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());

        Assert.Equal(nombre, await DescripcionDelConceptoAsync(w, d));
        Assert.Equal(1, await w.M.E.ContarAsync("fis_comprobante_concepto", $"documento_id = UUID_TO_BIN('{d}')"));
        var xmlDespues = await XmlSelladoAsync(w, c);
        Assert.Equal(nombre, Conceptos(xmlDespues).Single().Attribute("Descripcion")!.Value);
        Assert.Equal(Conceptos(xmlAntes).Single().Attribute("Descripcion")!.Value, Conceptos(xmlDespues).Single().Attribute("Descripcion")!.Value);
        var otra = await w.M.FacturarAsync(d);
        Assert.False(otra.Estado == HttpStatusCode.Created, otra.Texto);
        Assert.Equal(nombre, await DescripcionDelConceptoAsync(w, d));
        var datos = await w.M.E.EnOperacionAsync(s => s.GetRequiredService<ImprimirComprobante>()
            .DatosAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, c, CancellationToken.None));
        Assert.Equal(nombre, datos.Valor.Cfdi.Conceptos.Single().Descripcion);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_VEN_007_la_representacion_impresa_muestra_el_texto_sin_entidades()
    {
        using var w = await MundoAsync();
        var d = await VentaAsync(w, w.Especial);
        Assert.True((await w.M.FacturarAsync(d)).Estado == HttpStatusCode.Created);
        Assert.Equal(VueltaDeCola.Nada, await w.M.ProcesarAsync());
        var c = await ComprobanteDeAsync(w, d);
        var quien = await EscenarioFiscal.UsuarioAsync(w.M.E, "impresa760", "fis.comprobante.consultar");

        var pdf = await w.M.E.ObtenerAsync($"/api/v1/fis/comprobantes/{c}/pdf", quien);
        Assert.True(pdf.Estado == HttpStatusCode.OK, pdf.Texto);
        var datos = await w.M.E.EnOperacionAsync(s => s.GetRequiredService<ImprimirComprobante>()
            .DatosAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, c, CancellationToken.None));

        var esperado = await NombreDeLaLineaAsync(w, d) + " — Unidad: A&B <1>, Tracto \"rojo\" O'Neil";
        Assert.Equal(esperado, datos.Valor.Cfdi.Conceptos.Single().Descripcion);
        var textos = GeneradorDePdfDeComprobante.Textos(datos.Valor);
        Assert.Contains(textos, t => t.Contains("A&B", StringComparison.Ordinal));
        Assert.DoesNotContain(textos, t => t.Contains("&amp;", StringComparison.Ordinal) || t.Contains("&lt;", StringComparison.Ordinal) || t.Contains("&quot;", StringComparison.Ordinal));
    }
}
