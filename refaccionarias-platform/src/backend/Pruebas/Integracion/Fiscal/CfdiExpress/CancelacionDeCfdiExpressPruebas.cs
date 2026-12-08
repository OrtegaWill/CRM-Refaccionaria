using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;
using Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress.Falso;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress;

/// <summary>
/// Cancelación por el adaptador contra el falso (SPEC-FIS-002 §6.7; IT-429, FX5; CP-FIS-129, 131). Sin red ni MySQL ni llave real: la de cada prueba se genera al correr. Literales propios (L4):
/// la clave <c>{referencia}-c{n}</c>, las rutas y los códigos se escriben aquí. RFC genérico público y datos ficticios.
/// </summary>
public sealed class CancelacionDeCfdiExpressPruebas
{
    private const int Tope = 30_000;
    private const string Rfc = "XAXX010101000";
    private const string ClaveUno = "0123456789abcdef0123456789abcdef-c1";
    private const string ClaveDos = "0123456789abcdef0123456789abcdef-c2";
    private static readonly DateTimeOffset Inicio = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);
    private static readonly ReferenciaDeEnvio Referencia = new("0123456789abcdef0123456789abcdef");

    /// <summary>Ve cada petición de cancelación (clave) y, si se pide, corta después de que el falso la procesó (respuesta perdida) o mueve el reloj antes de bajar el acuse.</summary>
    private sealed class Cable(RelojManual reloj) : DelegatingHandler
    {
        private readonly ConcurrentQueue<string?> _claves = new();

        public bool PerderLaProximaRespuestaDeCancelar { get; set; }

        public TimeSpan? AvanzarAntesDelAcuse { get; set; }

        public IReadOnlyList<string?> ClavesDeCancelar => [.. _claves];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var esCancelar = request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath.EndsWith("/cancel", StringComparison.Ordinal);
            if (esCancelar)
            {
                _claves.Enqueue(request.Headers.TryGetValues("Idempotency-Key", out var v) ? v.Single() : null);
            }

            if (request.RequestUri!.AbsolutePath.StartsWith("/files/", StringComparison.Ordinal) && AvanzarAntesDelAcuse is { } lapso)
            {
                AvanzarAntesDelAcuse = null;
                reloj.Avanzar(lapso);
            }

            var respuesta = await base.SendAsync(request, cancellationToken);
            if (esCancelar && PerderLaProximaRespuestaDeCancelar)
            {
                PerderLaProximaRespuestaDeCancelar = false;
                respuesta.Dispose();
                throw new HttpRequestException(HttpRequestError.ResponseEnded, "Se cortó después de enviar (prueba).");
            }

            return respuesta;
        }
    }

    private sealed class Guardado : IComprobanteGuardado
    {
        public Task<ComprobanteBuscado?> LeerAsync(ReferenciaDeEnvio referencia, CancellationToken cancelacion) =>
            Task.FromResult<ComprobanteBuscado?>(new ComprobanteBuscado("FX", "1001", Rfc, 2417.63m));
    }

    private sealed class Mundo : IDisposable
    {
        private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "it429-" + Guid.NewGuid().ToString("N"));

        public Mundo()
        {
            Reloj = new RelojManual(Inicio);
            Falso = new FalsoDeCfdiExpress(Reloj);
            Cable = new Cable(Reloj) { InnerHandler = Falso };
            Directory.CreateDirectory(_carpeta);
            var archivo = Path.Combine(_carpeta, "llave");
            File.WriteAllText(archivo, "sk_test_" + Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)) + "\n");
            Adaptador = new AdaptadorDeCfdiExpress(
                Cable, new OpcionesDeCfdiExpress(new Uri("https://cfdi.prueba.invalid/"), archivo, "test", TimeSpan.FromHours(72), TimeSpan.FromMinutes(10)),
                Reloj, new Guardado(), NullLogger<AdaptadorDeCfdiExpress>.Instance);
            Protegido = new ProveedorProtegido(Adaptador);
        }

        public RelojManual Reloj { get; }

        public FalsoDeCfdiExpress Falso { get; }

        public Cable Cable { get; }

        public AdaptadorDeCfdiExpress Adaptador { get; }

        public ProveedorProtegido Protegido { get; }

        public string Uuid { get; private set; } = string.Empty;

        public async Task TimbrarAsync()
        {
            const string cuerpo = $$"""{"serie":"FX","folio":"1001","receiver":{"rfc":"{{Rfc}}"},"pricesIncludeTax":false,"lineDecimals":6,"items":[{"quantity":1,"unitPrice":2417.63}]}""";
            var solicitud = SolicitudDeTimbrado.Crear(Referencia, Encoding.UTF8.GetBytes(cuerpo), AmbientesFiscales.Pruebas) with { ArmadoNumero = 1 };
            Assert.IsType<ResultadoDeTimbrado.Timbrado>(await Protegido.TimbrarAsync(solicitud, CancellationToken.None));
            Uuid = Falso.Facturas.Single().Uuid!;
        }

        public Task<ResultadoDeCancelacion> CancelarAsync(int n, string motivo = "02") =>
            Protegido.CancelarAsync(new SolicitudDeCancelacion(Uuid, "EKU9003173C9", Rfc, 2417.63m, motivo, null, AmbientesFiscales.Pruebas, Referencia, n), CancellationToken.None);

        public void Dispose()
        {
            Adaptador.Dispose();
            Cable.Dispose();
            Directory.Delete(_carpeta, recursive: true);
        }
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_129a_el_post_de_cancelar_lleva_la_clave_referencia_guion_c_n_y_el_acuse_se_guarda()
    {
        using var m = new Mundo();
        await m.TimbrarAsync();

        var r = Assert.IsType<ResultadoDeCancelacion.Cancelado>(await m.CancelarAsync(1));

        Assert.Equal([ClaveUno], m.Cable.ClavesDeCancelar);
        Assert.Contains("Motivo=\"02\"", Encoding.UTF8.GetString(r.Acuse.Span), StringComparison.Ordinal);
        Assert.Equal(1, m.Falso.CancelacionesCobradas);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_129b_cancel_pending_es_en_proceso_y_sat_rejected_es_rechazada_con_su_estado_y_mensaje()
    {
        using var pendiente = new Mundo();
        await pendiente.TimbrarAsync();
        pendiente.Falso.Encolar(ComportamientoDelFalso.CancelacionEnEspera());
        Assert.IsType<ResultadoDeCancelacion.EnProceso>(await pendiente.CancelarAsync(1));
        Assert.IsType<ResultadoDeEstado.CancelacionEnProceso>(
            await pendiente.Protegido.ConsultarEstadoAsync(new DatosDeConsulta(pendiente.Uuid, "EKU9003173C9", Rfc, 2417.63m, AmbientesFiscales.Pruebas), CancellationToken.None));

        using var negada = new Mundo();
        await negada.TimbrarAsync();
        negada.Falso.Encolar(ComportamientoDelFalso.CancelacionNegada("NoCancelable", "Tiene relacionados."));
        var r = Assert.IsType<ResultadoDeCancelacion.Rechazada>(await negada.CancelarAsync(1));
        Assert.Equal(("NoCancelable", "Tiene relacionados."), (r.Codigo, r.Mensaje));
        Assert.Equal(0, negada.Falso.CancelacionesCobradas);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_129c_con_la_respuesta_perdida_el_reintento_lleva_la_misma_clave_y_se_cobra_una_cancelacion()
    {
        using var m = new Mundo();
        await m.TimbrarAsync();
        m.Cable.PerderLaProximaRespuestaDeCancelar = true;

        Assert.IsType<ResultadoDeCancelacion.NoSeSabe>(await m.CancelarAsync(1));
        Assert.IsType<ResultadoDeCancelacion.Cancelado>(await m.CancelarAsync(1));

        Assert.Equal([ClaveUno, ClaveUno], m.Cable.ClavesDeCancelar);
        Assert.Equal(1, m.Falso.CancelacionesCobradas);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_129d_tras_una_respuesta_definitiva_la_solicitud_nueva_usa_la_clave_siguiente()
    {
        using var m = new Mundo();
        await m.TimbrarAsync();
        m.Falso.Encolar(ComportamientoDelFalso.CancelacionNegada("NoCancelable", "Tiene relacionados."));

        Assert.IsType<ResultadoDeCancelacion.Rechazada>(await m.CancelarAsync(1));
        Assert.IsType<ResultadoDeCancelacion.Cancelado>(await m.CancelarAsync(2));

        Assert.Equal([ClaveUno, ClaveDos], m.Cable.ClavesDeCancelar);
        Assert.Equal(1, m.Falso.CancelacionesCobradas);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_131a_con_la_liga_del_acuse_vencida_se_renueva_y_el_acuse_se_guarda()
    {
        using var m = new Mundo();
        await m.TimbrarAsync();
        m.Cable.AvanzarAntesDelAcuse = TimeSpan.FromMinutes(16);

        var r = Assert.IsType<ResultadoDeCancelacion.Cancelado>(await m.CancelarAsync(1));

        Assert.Contains("Acuse", Encoding.UTF8.GetString(r.Acuse.Span), StringComparison.Ordinal);
        Assert.Equal(1, m.Falso.CancelacionesCobradas);
    }
}
