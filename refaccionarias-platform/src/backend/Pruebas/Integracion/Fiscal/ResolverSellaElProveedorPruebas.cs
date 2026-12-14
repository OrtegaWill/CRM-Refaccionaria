using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>Un proveedor que sella él (como CFDI Express) y cuyo envío siempre se corta; la descarga devuelve el XML que fija la prueba. Nunca timbra por su cuenta.</summary>
internal sealed class ProveedorQueSellaYSeCorta(ProveedorEspia espia) : IProveedorTimbrado
{
    public byte[]? Descarga { get; set; }

    public string Clave => espia.Clave;

    public bool EsDeDesarrollo => true;

    public CapacidadesDeProveedor Capacidades => espia.Capacidades with { SellaElEmisor = false, DescuentoPorConcepto = false };

    public Task<ResultadoDeTimbrado> TimbrarAsync(SolicitudDeTimbrado s, CancellationToken c) =>
        Task.FromResult<ResultadoDeTimbrado>(new ResultadoDeTimbrado.NoSeSabe("Se cortó la respuesta."));

    public Task<ResultadoDeBusqueda> BuscarAsync(ReferenciaDeEnvio r, CancellationToken c) => espia.BuscarAsync(r, c);

    public Task<ResultadoDeCancelacion> CancelarAsync(SolicitudDeCancelacion s, CancellationToken c) => espia.CancelarAsync(s, c);

    public Task<ResultadoDeEstado> ConsultarEstadoAsync(DatosDeConsulta d, CancellationToken c) => espia.ConsultarEstadoAsync(d, c);

    public Task<ResultadoDeDescarga> DescargarAsync(string uuid, TipoDeArchivo tipo, CancellationToken c) =>
        Task.FromResult<ResultadoDeDescarga>(Descarga is null ? new ResultadoDeDescarga.NoExiste() : new ResultadoDeDescarga.Archivo(Descarga));

    public Task<ResultadoDePrueba> ProbarAsync(CancellationToken c) => espia.ProbarAsync(c);
}

/// <summary>
/// Revisión fiscal de IT-592 (SPEC-FIS-001 §6.1 punto 8; SPEC-FIS-002 §6.4): cuando sella el proveedor no hay sello nuestro que comparar, así que <c>POST /comprobantes/{id}/resolver</c>
/// coteja serie, folio, RFC del receptor y total del XML descargado. El folio fiscal de otra factura no se liga. Datos ficticios; literales propios (L4).
/// </summary>
public sealed class ResolverSellaElProveedorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Uuid = "5A1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C4D";

    private static string Donde(Guid id) => $"comprobante_id = UUID_TO_BIN('{id}')";

    private async Task<MundoDeTimbrado> MundoAsync()
    {
        var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto, s =>
        {
            s.RemoveAll<IProveedorTimbrado>();
            s.AddSingleton(p => new ProveedorQueSellaYSeCorta(p.GetRequiredService<ProveedorEspia>()));
            s.AddSingleton<IProveedorTimbrado>(p => p.GetRequiredService<ProveedorQueSellaYSeCorta>());
        });
        await m.E.EjecutarAsync(
            "INSERT INTO fis_credencial (id, empresa_id, proveedor, ambiente, emisor_en_proveedor, contenido_cifrado, nonce, etiqueta, version_llave, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'simulado', 'simulado', 'mer_inventado_resolver', 0x00, REPEAT(0x00, 12), REPEAT(0x00, 16), 1, UTC_TIMESTAMP(3))");
        return m;
    }

    private static byte[] Xml(string serie, string folio, string rfc, decimal total) => Encoding.UTF8.GetBytes(
        "<cfdi:Comprobante xmlns:cfdi=\"http://www.sat.gob.mx/cfd/4\" xmlns:tfd=\"http://www.sat.gob.mx/TimbreFiscalDigital\" Version=\"4.0\" "
        + $"Serie=\"{serie}\" Folio=\"{folio}\" Total=\"{total.ToString("0.00", CultureInfo.InvariantCulture)}\"><cfdi:Receptor Rfc=\"{rfc}\"/><cfdi:Complemento>"
        + $"<tfd:TimbreFiscalDigital UUID=\"{Uuid}\" NoCertificadoSAT=\"00001000000700000009\" FechaTimbrado=\"2026-12-13T10:00:00\"/></cfdi:Complemento></cfdi:Comprobante>");

    /// <summary>Envío cortado y 80 horas sin prueba: por confirmar con atención (caso 4).</summary>
    private static async Task<Guid> PorConfirmarAsync(MundoDeTimbrado m)
    {
        m.Simulador.ConsultaPorReferencia = false;
        var id = await m.ComprobanteAsync();
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_xml", $"{Donde(id)} AND tipo = 'solicitud'"));
        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());
        m.E.Reloj.Avanzar(TimeSpan.FromHours(80));
        await m.ProcesarAsync();
        Assert.Equal("porConfirmar", await m.EstadoAsync(id));
        return id;
    }

    private static async Task<(string Serie, string Folio, string Rfc, decimal Total)> GuardadoAsync(MundoDeTimbrado m, Guid id) => (
        await m.E.ConsultarEscalarAsync<string>($"SELECT serie FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"),
        await m.E.ConsultarEscalarAsync<string>($"SELECT folio FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"),
        await m.E.ConsultarEscalarAsync<string>($"SELECT receptor_rfc FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"),
        await m.E.ConsultarEscalarAsync<decimal>($"SELECT total FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));

    private static async Task<RespuestaHttp> ResolverAsync(MundoDeTimbrado m, Guid id)
    {
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "resuelve", "fis.factura.cancelar");
        var version = await m.E.ConsultarEscalarAsync<int>($"SELECT version FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')");
        return await m.E.ConClaveAsync(HttpMethod.Post, $"/api/v1/fis/comprobantes/{id}/resolver", quien,
            new { resultado = "timbrado", uuid = Uuid, observaciones = "Visto en el portal del proveedor.", version }, Guid.NewGuid().ToString());
    }

    [Theory(Timeout = 300_000)]
    [InlineData("serie")]
    [InlineData("folio")]
    [InlineData("rfc")]
    [InlineData("total")]
    [InlineData("dosCentavos")]
    public async Task IT592_resolver_con_el_folio_fiscal_de_otro_documento_se_rechaza_cuando_sella_el_proveedor(string distinto)
    {
        using var m = await MundoAsync();
        var id = await PorConfirmarAsync(m);
        var g = await GuardadoAsync(m, id);
        m.E.Servicios.GetRequiredService<ProveedorQueSellaYSeCorta>().Descarga = Xml(
            distinto == "serie" ? g.Serie + "X" : g.Serie,
            distinto == "folio" ? g.Folio + "9" : g.Folio,
            distinto == "rfc" ? "XEXX010101000" : g.Rfc,
            distinto == "total" ? g.Total + 1m : distinto == "dosCentavos" ? g.Total + 0.02m : g.Total);

        var r = await ResolverAsync(m, id);

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("porConfirmar", await m.EstadoAsync(id));
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_xml", $"{Donde(id)} AND tipo = 'noReconocido'"));
        Assert.Equal(0, await m.E.ContarAsync("fis_comprobante_xml", $"{Donde(id)} AND tipo = 'timbrado'"));
        Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"{Donde(id)} AND operacion = 'resolver' AND resultado = 'noReconocido'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT592_resolver_con_el_xml_del_mismo_comprobante_lo_timbra_cuando_sella_el_proveedor()
    {
        using var m = await MundoAsync();
        var id = await PorConfirmarAsync(m);
        var g = await GuardadoAsync(m, id);
        m.E.Servicios.GetRequiredService<ProveedorQueSellaYSeCorta>().Descarga = Xml(g.Serie, g.Folio, g.Rfc, g.Total);

        var r = await ResolverAsync(m, id);

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal(Uuid, await m.UuidAsync(id), ignoreCase: true);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT592_DEC245_resolver_con_un_centavo_de_diferencia_timbra_con_la_tolerancia_configurada()
    {
        using var m = await MundoAsync();
        var id = await PorConfirmarAsync(m);
        var g = await GuardadoAsync(m, id);
        m.E.Servicios.GetRequiredService<ProveedorQueSellaYSeCorta>().Descarga = Xml(g.Serie, g.Folio, g.Rfc, g.Total + 0.01m);
        var leido = await new ComprobanteGuardadoEnSql(m.E.Servicios.GetRequiredService<IServiceScopeFactory>())
            .LeerAsync(new ReferenciaDeEnvio(id.ToString("N")), CancellationToken.None);

        var r = await ResolverAsync(m, id);

        Assert.Equal(1, leido?.ToleranciaEnCentavos);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("timbrado", await m.EstadoAsync(id));
    }
}
