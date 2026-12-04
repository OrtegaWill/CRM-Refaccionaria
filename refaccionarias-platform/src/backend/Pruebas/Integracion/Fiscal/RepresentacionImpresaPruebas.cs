using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Impresion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 16 (US-FIS-002, iteración E): <c>GET /comprobantes/{id}/pdf</c> contra el simulador. Solo con timbre (409 <c>fis.comprobante.sin_timbrar</c>), del XML timbrado,
/// sin guardarse, con «SIN VALIDEZ FISCAL» fuera de producción y «CANCELADO» si se canceló. Permiso <c>fis.comprobante.consultar</c>; lo de otra sucursal no existe (BR-CORE-001).
/// </summary>
public sealed class RepresentacionImpresaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Base = "/api/v1/fis/comprobantes";

    [Fact(Timeout = 300_000)]
    public async Task Punto16_el_pdf_sale_del_xml_timbrado_y_sin_timbre_es_409()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var id = await m.ComprobanteAsync();
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "consulta", "fis.comprobante.consultar");

        var antes = await m.E.ObtenerAsync($"{Base}/{id}/pdf", quien);
        Assert.True(antes.Estado == HttpStatusCode.Conflict, antes.Texto);
        Assert.Equal("fis.comprobante.sin_timbrar", antes.Codigo);
        Assert.DoesNotContain("%PDF", antes.Texto, StringComparison.Ordinal);

        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());
        var uuid = await m.UuidAsync(id);
        var xmlAntes = await m.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fis_comprobante_xml");

        var r = await m.E.ObtenerAsync($"{Base}/{id}/pdf", quien);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        var pdf = await r.Original.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Equal("application/pdf", r.Original.Content.Headers.ContentType!.MediaType);
        Assert.Equal($"{uuid}.pdf", r.Original.Content.Headers.ContentDisposition!.FileName!.Trim('"'));
        Assert.Equal("nosniff", Assert.Single(r.Original.Headers.GetValues("X-Content-Type-Options").Distinct()));
        Assert.Contains("no-store", r.Original.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        Assert.Equal(xmlAntes, await m.E.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM fis_comprobante_xml"));

        // Lo impreso es lo del XML timbrado guardado: folio fiscal, folio de la venta y, en el simulador, «SIN VALIDEZ FISCAL».
        var datos = await DatosAsync(m, id);
        Assert.Equal(uuid, datos.Cfdi.Timbre.Uuid);
        Assert.Equal(["SIN VALIDEZ FISCAL"], GeneradorDePdfDeComprobante.Marcas(datos));
        var folio = await m.E.ConsultarEscalarAsync<string>($"SELECT documento_folio FROM fis_comprobante_documento WHERE comprobante_id = UUID_TO_BIN('{id}')");
        Assert.Equal([folio], datos.FoliosDeVenta);
        Assert.Contains(GeneradorDePdfDeComprobante.Textos(datos), t => t.Contains($"Folio de la venta: {folio}", StringComparison.Ordinal));

        // Cancelado: lleva la marca.
        await m.E.EjecutarAsync($"UPDATE fis_comprobante SET estado = 'cancelado' WHERE id = UUID_TO_BIN('{id}')");
        Assert.Equal(["CANCELADO", "SIN VALIDEZ FISCAL"], GeneradorDePdfDeComprobante.Marcas(await DatosAsync(m, id)));
        Assert.Equal(HttpStatusCode.OK, (await m.E.ObtenerAsync($"{Base}/{id}/pdf", quien)).Estado);

        // Un byte distinto del que se timbró no se imprime.
        await m.E.EjecutarAsync($"UPDATE fis_comprobante_xml SET contenido = CONCAT(contenido, ' ') WHERE comprobante_id = UUID_TO_BIN('{id}') AND tipo = 'timbrado'");
        var alterado = await m.E.ObtenerAsync($"{Base}/{id}/pdf", quien);
        Assert.Equal(HttpStatusCode.InternalServerError, alterado.Estado);
        Assert.DoesNotContain("%PDF", alterado.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto16_rechazado_es_409_sin_permiso_403_y_otra_sucursal_404()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var rechazado = await m.ComprobanteAsync();
        m.Simulador.Programar(MundoDeTimbrado.Referencia(rechazado), Plataforma.Fiscal.Simulador.GuionDeTimbrado.Rechaza);
        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());
        Assert.Equal("rechazado", await m.EstadoAsync(rechazado));
        var timbrado = await m.ComprobanteAsync();
        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());
        Assert.Equal("timbrado", await m.EstadoAsync(timbrado));
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "consulta", "fis.comprobante.consultar");
        var sinPermiso = await EscenarioFiscal.UsuarioAsync(m.E, "solo-emite", "fis.factura.emitir");

        var r = await m.E.ObtenerAsync($"{Base}/{rechazado}/pdf", quien);
        Assert.Equal(HttpStatusCode.Conflict, r.Estado);
        Assert.Equal("fis.comprobante.sin_timbrar", r.Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, (await m.E.ObtenerAsync($"{Base}/{timbrado}/pdf", sinPermiso)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await m.E.ObtenerAsync($"{Base}/{Guid.CreateVersion7()}/pdf", quien)).Estado);

        var ajena = EscenarioDeSesion.OtraSucursalId;
        foreach (var tabla in new[] { "fis_comprobante", "fis_comprobante_documento", "fis_comprobante_xml", "fis_cola" })
        {
            await m.E.EjecutarAsync($"UPDATE {tabla} SET sucursal_id = UUID_TO_BIN('{ajena}')");
        }

        var ajeno = await m.E.ObtenerAsync($"{Base}/{timbrado}/pdf", quien);
        Assert.Equal(HttpStatusCode.NotFound, ajeno.Estado);
        Assert.Equal("core.no_existe", ajeno.Codigo);
    }

    private static async Task<DatosDeImpresion> DatosAsync(MundoDeTimbrado m, Guid id)
    {
        var r = await m.E.EnOperacionAsync(s => s.GetRequiredService<ImprimirComprobante>()
            .DatosAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, id, CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        return r.Valor;
    }
}
