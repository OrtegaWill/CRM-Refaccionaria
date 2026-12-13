using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;
using Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress.Falso;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress;

/// <summary>
/// IT-592 (SPEC-FIS-002, hallazgos de IT-590 en el sandbox): la nota de crédito va por su ruta, el folio propio se lee de <c>folioText</c>, la cancelación repetida con 400 se resuelve consultando
/// y la llave sale de la credencial guardada (solo <c>sk_test_</c>). Contra el falso, sin red ni MySQL. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class NotaYCredencialDeCfdiExpressPruebas
{
    private const int Tope = 30_000;
    private const string Rfc = "XAXX010101000";
    private static readonly DateTimeOffset Inicio = new(2026, 12, 13, 15, 0, 0, TimeSpan.Zero);
    private static readonly ReferenciaDeEnvio Referencia = new("fedcba9876543210fedcba9876543210");
    private static readonly ReferenciaDeEnvio ReferenciaDeNota = new("00112233445566778899aabbccddeeff");

    private const string Factura = $$"""{"merchantId":"mer_x","serie":"FX","folio":"1001","receiver":{"rfc":"{{Rfc}}"},"pricesIncludeTax":false,"lineDecimals":6,"items":[{"quantity":1,"unitPrice":2417.63}]}""";

    private sealed class Guardado(string serie, string folio) : IComprobanteGuardado
    {
        public Task<ComprobanteBuscado?> LeerAsync(ReferenciaDeEnvio referencia, CancellationToken cancelacion) =>
            Task.FromResult<ComprobanteBuscado?>(new ComprobanteBuscado(serie, folio, Rfc, 2417.63m));
    }

    private sealed class FuenteFija(string llave) : IFuenteDeLlave
    {
        public List<ReferenciaDeEnvio?> Pedidas { get; } = [];

        public Task<(string? Llave, string? Problema)> LeerAsync(ReferenciaDeEnvio? referencia, string? emisorRfc, CancellationToken cancelacion)
        {
            Pedidas.Add(referencia);
            return Task.FromResult<(string?, string?)>((llave, null));
        }
    }

    private sealed class Bearer : DelegatingHandler
    {
        public List<string?> Vistas { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Vistas.Add(request.Headers.Authorization?.Parameter);
            return base.SendAsync(request, cancellationToken);
        }
    }

    private sealed class Mundo : IDisposable
    {
        public Mundo(string folioGuardado = "1001", IFuenteDeLlave? fuente = null, string? archivo = null)
        {
            Reloj = new RelojManual(Inicio);
            Falso = new FalsoDeCfdiExpress(Reloj);
            Cable = new Bearer { InnerHandler = Falso };
            Adaptador = new AdaptadorDeCfdiExpress(
                Cable, new OpcionesDeCfdiExpress(new Uri("https://cfdi.prueba.invalid/"), archivo ?? string.Empty, "test", TimeSpan.FromHours(72), TimeSpan.FromMinutes(10)),
                Reloj, new Guardado("FX", folioGuardado), NullLogger<AdaptadorDeCfdiExpress>.Instance, fuente ?? new FuenteFija(LlaveNueva()));
            Protegido = new ProveedorProtegido(Adaptador);
        }

        public RelojManual Reloj { get; }

        public FalsoDeCfdiExpress Falso { get; }

        public Bearer Cable { get; }

        public AdaptadorDeCfdiExpress Adaptador { get; }

        public ProveedorProtegido Protegido { get; }

        public Task<ResultadoDeTimbrado> TimbrarAsync(string cuerpo, ReferenciaDeEnvio referencia, DateTimeOffset? primerEnvio = null) =>
            Protegido.TimbrarAsync(SolicitudDeTimbrado.Crear(referencia, Encoding.UTF8.GetBytes(cuerpo), AmbientesFiscales.Pruebas) with { ClavePrimerEnvioEn = primerEnvio }, CancellationToken.None);

        public Task<ResultadoDeCancelacion> CancelarAsync(string uuid, int n) =>
            Protegido.CancelarAsync(new SolicitudDeCancelacion(uuid, "EKU9003173C9", Rfc, 2417.63m, "02", null, AmbientesFiscales.Pruebas, Referencia, n), CancellationToken.None);

        public void Dispose()
        {
            Adaptador.Dispose();
            Cable.Dispose();
        }
    }

    private static string LlaveNueva() => "sk_test_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    [Fact(Timeout = Tope)]
    public async Task IT592_la_nota_de_credito_va_a_credit_notes_y_la_factura_a_invoices()
    {
        using var m = new Mundo();
        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await m.TimbrarAsync(Factura, Referencia));
        var uuid = m.Falso.Facturas.Single().Uuid!;
        var nota = $$"""{"merchantId":"mer_x","serie":"FX","folio":"1001","relatedUuid":"{{uuid}}","tipoRelacion":"01","receiver":{"rfc":"{{Rfc}}"},"pricesIncludeTax":false,"lineDecimals":6,"items":[{"quantity":1,"unitPrice":2417.63}]}""";

        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await m.TimbrarAsync(nota, ReferenciaDeNota));

        Assert.Equal(["/v1/invoices", "/v1/credit_notes"], m.Falso.RutasDeAlta);
    }

    // Mutación 2 de la ficha: con «folio» (la secuencia interna, aquí 1) en lugar de «folioText» la búsqueda con la clave vencida no encuentra el comprobante.
    [Fact(Timeout = Tope)]
    public async Task IT592_con_la_clave_vencida_el_comprobante_se_encuentra_por_folioText()
    {
        using var m = new Mundo(folioGuardado: "1001");
        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await m.TimbrarAsync(Factura, Referencia));
        m.Reloj.Avanzar(TimeSpan.FromHours(80));

        var r = await m.TimbrarAsync(Factura, Referencia, primerEnvio: Inicio);

        // Encontrado por la búsqueda y consultado por id: el XML del mismo documento, sin otro POST ni otro timbre.
        Assert.IsType<ResultadoDeTimbrado.Timbrado>(r);
        Assert.Equal("inv_000001", r.ProveedorDocumentoId);
        Assert.Equal(1, m.Falso.Timbres);
        Assert.Single(m.Falso.RutasDeAlta);
        Assert.Equal("1001", RecursoDelProveedor.Leer("""{"id":"inv_9","status":"stamped","livemode":false,"serie":"FX","folio":7,"folioText":"1001"}""")!.Folio);
    }

    [Fact(Timeout = Tope)]
    public async Task IT592_la_cancelacion_repetida_que_responde_400_se_resuelve_consultando_y_no_cobra_otra()
    {
        using var m = new Mundo();
        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await m.TimbrarAsync(Factura, Referencia));
        var uuid = m.Falso.Facturas.Single().Uuid!;
        Assert.IsType<ResultadoDeCancelacion.Cancelado>(await m.CancelarAsync(uuid, 1));
        m.Falso.CancelacionRepetidaCon400 = true;

        var otra = await m.CancelarAsync(uuid, 1);

        Assert.IsType<ResultadoDeCancelacion.Cancelado>(otra);
        Assert.Equal(1, m.Falso.CancelacionesCobradas);
    }

    [Fact(Timeout = Tope)]
    public async Task IT592_la_llave_sale_de_la_credencial_guardada_y_no_del_archivo()
    {
        var guardada = LlaveNueva();
        var fuente = new FuenteFija(guardada);
        var carpeta = Path.Combine(Path.GetTempPath(), "it592-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        try
        {
            var archivo = Path.Combine(carpeta, "llave");
            await File.WriteAllTextAsync(archivo, LlaveNueva());
            using var m = new Mundo(fuente: fuente, archivo: archivo);

            Assert.IsType<ResultadoDeTimbrado.Timbrado>(await m.TimbrarAsync(Factura, Referencia));

            Assert.Equal(Referencia, fuente.Pedidas[0]);
            Assert.All(m.Cable.Vistas.Where(v => v is not null), v => Assert.Equal(guardada, v));
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    // Mutación 3 de la ficha: una llave sk_live_ guardada en el ambiente de pruebas no sale.
    [Theory]
    [InlineData("sk_live_abcdef0123456789", false)]
    [InlineData("sk_test_", false)]
    [InlineData("sk_test_abcdef0123456789", true)]
    public void IT592_en_pruebas_solo_se_acepta_una_llave_sk_test(string llave, bool aceptada)
    {
        var (valor, problema) = LlaveDeLaCredencial.Aceptar(llave);

        Assert.Equal(aceptada, valor is not null);
        Assert.Equal(aceptada ? null : LlaveDeLaCredencial.NoCorresponde, problema);
    }

    [Fact(Timeout = Tope)]
    public async Task IT592_sin_credencial_ni_archivo_la_cuenta_queda_detenida_sin_llamar()
    {
        using var m = new Mundo(fuente: new SinLlave());

        var r = await m.TimbrarAsync(Factura, Referencia);

        Assert.IsType<ResultadoDeTimbrado.CuentaDetenida>(r);
        Assert.Empty(m.Cable.Vistas);
    }

    // Revisión fiscal de IT-592: con varias empresas, probar y descargar (sin referencia) usan la credencial de la sesión, nunca la de otra.
    [Fact]
    public async Task IT592_sin_referencia_la_empresa_es_la_de_la_sesion_y_no_la_unica_ni_la_del_emisor()
    {
        var sesion = Guid.Parse("0190aaaa-0000-7000-8000-000000000001");
        var otra = Guid.Parse("0190bbbb-0000-7000-8000-000000000002");
        var delComprobante = Guid.Parse("0190cccc-0000-7000-8000-000000000003");
        Func<Task<Guid?>> unica = () => Task.FromResult<Guid?>(otra);
        Func<Task<Guid?>> emisor = () => Task.FromResult<Guid?>(otra);

        Assert.Equal(sesion, await LlaveDeLaCredencial.Elegir(null, sesion, emisor, unica));
        Assert.Equal(delComprobante, await LlaveDeLaCredencial.Elegir(() => Task.FromResult<Guid?>(delComprobante), sesion, emisor, unica));
        Assert.Equal(otra, await LlaveDeLaCredencial.Elegir(null, null, null, unica));

        Assert.Null(EmpresaDeLaLlamada.Actual);
        using (EmpresaDeLaLlamada.Fijar(sesion))
        {
            await Task.Yield();
            Assert.Equal(sesion, EmpresaDeLaLlamada.Actual);
        }

        Assert.Null(EmpresaDeLaLlamada.Actual);
    }

    private sealed class SinLlave : IFuenteDeLlave
    {
        public Task<(string? Llave, string? Problema)> LeerAsync(ReferenciaDeEnvio? referencia, string? emisorRfc, CancellationToken cancelacion) =>
            Task.FromResult<(string?, string?)>((null, LlaveDeLaCredencial.SinCredencial));
    }
}
