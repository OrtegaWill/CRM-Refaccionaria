using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;
using Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress.Falso;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress;

/// <summary>
/// Adaptador de CFDI Express contra el falso de IT-414 (SPEC-FIS-002 §6.2, §6.2.1, §6.3, §6.7; IT-416, FX3). Sin red, sin MySQL y sin la llave real: la de cada prueba se genera al correr y vive
/// en un archivo temporal. Literales propios (L4): la clave de idempotencia, las rutas y los códigos se escriben aquí. RFC genérico público y datos ficticios.
/// </summary>
public sealed class AdaptadorDeCfdiExpressPruebas
{
    private const int Tope = 30_000;
    private const string Rfc = "XAXX010101000";
    private static readonly DateTimeOffset Inicio = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);
    private static readonly ReferenciaDeEnvio Referencia = new("0123456789abcdef0123456789abcdef");

    /// <summary>Falso, espía de transporte, reloj, llave temporal y adaptador. El espía ve la petición antes que el falso.</summary>
    private sealed class Escenario : IDisposable
    {
        private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "it416-" + Guid.NewGuid().ToString("N"));

        public Escenario(ComprobanteBuscado? guardado = null, string? llave = null, OpcionesDelFalso? opciones = null)
        {
            Reloj = new RelojManual(Inicio);
            Falso = new FalsoDeCfdiExpress(Reloj, opciones);
            Espia = new Espia(Reloj) { InnerHandler = Falso };
            Directory.CreateDirectory(_carpeta);
            Llave = llave ?? "sk_test_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
            ArchivoDeLlave = Path.Combine(_carpeta, "llave");
            File.WriteAllText(ArchivoDeLlave, Llave + "\n");
            Registro = new RegistroEspia();
            Guardado = guardado ?? new ComprobanteBuscado("FX", "1001", Rfc, 2417.63m);
            Adaptador = new AdaptadorDeCfdiExpress(
                Espia, new OpcionesDeCfdiExpress(new Uri("https://cfdi.prueba.invalid/"), ArchivoDeLlave, "test", TimeSpan.FromHours(72), TimeSpan.FromMinutes(10)),
                Reloj, new GuardadoFijo(() => Guardado), Registro);
            Protegido = new ProveedorProtegido(Adaptador);
        }

        public RelojManual Reloj { get; }

        public FalsoDeCfdiExpress Falso { get; }

        public Espia Espia { get; }

        public string Llave { get; }

        public string ArchivoDeLlave { get; }

        public RegistroEspia Registro { get; }

        public ComprobanteBuscado? Guardado { get; set; }

        public AdaptadorDeCfdiExpress Adaptador { get; }

        public ProveedorProtegido Protegido { get; }

        public int Posts => Falso.Peticiones.Count(p => p == "POST /v1/invoices");

        public Task<ResultadoDeTimbrado> TimbrarAsync(string? cuerpo = null, string? id = null, DateTimeOffset? primerEnvio = null, int armado = 1) =>
            Protegido.TimbrarAsync(Solicitud(cuerpo, id, primerEnvio, armado), CancellationToken.None);

        /// <summary>Alta directa en el falso (otro documento del proveedor), con otra clave.</summary>
        public async Task AltaDirectaAsync(string folio, string clave)
        {
            using var http = new HttpClient(Falso, disposeHandler: false) { BaseAddress = new Uri("https://falso.invalid") };
            using var p = new HttpRequestMessage(HttpMethod.Post, "/v1/invoices") { Content = new StringContent(Cuerpo(folio), Encoding.UTF8, "application/json") };
            p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Llave);
            p.Headers.Add("Idempotency-Key", clave);
            using var r = await http.SendAsync(p);
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        }

        public void Dispose()
        {
            Adaptador.Dispose();
            Espia.Dispose();
            Directory.Delete(_carpeta, recursive: true);
            Assert.DoesNotContain(Registro.Lineas, l => l.Contains(Llave, StringComparison.Ordinal) || l.Contains("sk_test", StringComparison.Ordinal));
        }
    }

    /// <summary>Cuerpo de la solicitud (lo que FX4 armará): un concepto de 2417.63 sin impuesto; el total marcador del falso da 2417.63.</summary>
    private static string Cuerpo(string folio = "1001", string precio = "2417.63") =>
        $$"""{"serie":"FX","folio":"{{folio}}","receiver":{"rfc":"{{Rfc}}"},"pricesIncludeTax":false,"lineDecimals":6,"items":[{"quantity":1,"unitPrice":{{precio}}}]}""";

    private static SolicitudDeTimbrado Solicitud(string? cuerpo, string? id, DateTimeOffset? primerEnvio, int armado) =>
        SolicitudDeTimbrado.Crear(Referencia, Encoding.UTF8.GetBytes(cuerpo ?? Cuerpo()), AmbientesFiscales.Pruebas) with
        {
            ArmadoNumero = armado,
            ProveedorDocumentoId = id,
            ClavePrimerEnvioEn = primerEnvio,
        };

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_100_timbra_con_bearer_y_clave_referencia_armado_y_descarga_sin_llave()
    {
        using var e = new Escenario();

        var r = await e.TimbrarAsync();

        var timbrado = Assert.IsType<ResultadoDeTimbrado.Timbrado>(r);
        Assert.Contains("UUID=", Encoding.UTF8.GetString(timbrado.Xml.Span), StringComparison.Ordinal);
        Assert.Equal("inv_000001", r.ProveedorDocumentoId);
        Assert.Equal(1, e.Falso.Timbres);
        var alta = Assert.Single(e.Espia.Vistas, v => v.Metodo == "POST");
        Assert.Equal("https://cfdi.prueba.invalid/v1/invoices", alta.Uri);
        Assert.Equal("0123456789abcdef0123456789abcdef-1", alta.Clave);
        Assert.Equal("Bearer " + e.Llave, alta.Autorizacion);
        var descarga = Assert.Single(e.Espia.Vistas, v => v.Uri.Contains("/files/", StringComparison.Ordinal));
        Assert.Null(descarga.Autorizacion);
        Assert.All(e.Espia.Vistas.Where(v => v.Autorizacion is not null), v => Assert.StartsWith("https://cfdi.prueba.invalid/", v.Uri, StringComparison.Ordinal));
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_101_y_118_corte_con_timbre_no_se_sabe_y_el_reenvio_con_la_misma_clave_trae_el_mismo_folio_fiscal()
    {
        using var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.CorteDeConexion(conTimbre: true));

        var primero = await e.TimbrarAsync();
        var otra = await e.TimbrarAsync(primerEnvio: Inicio);

        Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(primero);
        var ya = Assert.IsType<ResultadoDeTimbrado.YaTimbrado>(otra);
        Assert.Equal(e.Falso.Facturas.Single().Uuid, ya.Uuid);
        Assert.NotNull(ya.Xml);
        Assert.Equal(1, e.Falso.Timbres);
        Assert.Equal(2, e.Espia.Vistas.Count(v => v.Clave == "0123456789abcdef0123456789abcdef-1"));
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_110_sin_conexion_antes_de_abrir_no_enviado_y_corte_despues_no_se_sabe()
    {
        using var e = new Escenario();
        e.Espia.FallarAntesDeAbrir = true;

        Assert.IsType<ResultadoDeTimbrado.NoEnviado>(await e.TimbrarAsync());
        Assert.Empty(e.Falso.Peticiones);

        e.Espia.FallarAntesDeAbrir = false;
        e.Falso.Encolar(ComportamientoDelFalso.CorteDeConexion(conTimbre: false));
        Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await e.TimbrarAsync());
        Assert.Equal(0, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_108_sin_saldo_o_con_llave_ajena_o_sin_archivo_cuenta_detenida_sin_decir_la_llave()
    {
        using (var e = new Escenario())
        {
            e.Falso.QuitarSaldo();
            Assert.IsType<ResultadoDeTimbrado.CuentaDetenida>(await e.TimbrarAsync());
        }

        var viva = "sk_live_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        using (var e = new Escenario(llave: viva))
        {
            var r = Assert.IsType<ResultadoDeTimbrado.CuentaDetenida>(await e.TimbrarAsync());
            Assert.DoesNotContain("sk_", r.Motivo, StringComparison.Ordinal);
            Assert.Empty(e.Espia.Vistas);
            Assert.DoesNotContain(e.Registro.Lineas, l => l.Contains("sk_live", StringComparison.Ordinal));
        }

        using (var e = new Escenario())
        {
            File.Delete(e.ArchivoDeLlave);
            var r = Assert.IsType<ResultadoDeTimbrado.CuentaDetenida>(await e.TimbrarAsync());
            Assert.DoesNotContain(e.ArchivoDeLlave, r.Motivo, StringComparison.Ordinal);
            Assert.Empty(e.Espia.Vistas);
        }
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_116_el_429_es_no_disponible_con_el_plazo_del_retry_after()
    {
        using var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.Limite(37));

        var r = Assert.IsType<ResultadoDeTimbrado.NoDisponible>(await e.TimbrarAsync());

        Assert.Equal(TimeSpan.FromSeconds(37), r.ReintentarDespues);
        Assert.Equal(0, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_117_con_202_guarda_el_id_y_despues_solo_consulta_sin_post()
    {
        using var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.EnProceso());

        var aceptado = Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await e.TimbrarAsync());
        Assert.False(aceptado.RequiereAtencion);
        Assert.Equal("inv_000001", aceptado.ProveedorDocumentoId);

        Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await e.TimbrarAsync(id: "inv_000001", primerEnvio: Inicio));
        e.Falso.Resolver("inv_000001");
        e.Reloj.Avanzar(TimeSpan.FromHours(80));
        var r = await e.TimbrarAsync(id: "inv_000001", primerEnvio: Inicio);

        Assert.IsType<ResultadoDeTimbrado.Timbrado>(r);
        Assert.Equal("inv_000001", r.ProveedorDocumentoId);
        Assert.Equal(1, e.Posts);
        Assert.Equal(2, e.Falso.Peticiones.Count(p => p == "GET /v1/invoices/inv_000001"));
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_119_con_el_alta_en_curso_el_segundo_envio_recibe_409_y_no_se_sabe()
    {
        using var e = new Escenario();
        var compuerta = e.Falso.Retener();
        var primero = e.TimbrarAsync();
        await compuerta.EntroAsync.WaitAsync(TimeSpan.FromSeconds(20));

        var segundo = await e.TimbrarAsync(primerEnvio: Inicio);
        compuerta.Liberar();

        Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(segundo);
        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await primero.WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_120_reuso_de_clave_con_otros_bytes_pide_atencion_sin_timbrar_otra_vez()
    {
        using var e = new Escenario();
        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await e.TimbrarAsync());

        var r = Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await e.TimbrarAsync(Cuerpo(precio: "2417.64"), primerEnvio: Inicio));

        Assert.True(r.RequiereAtencion);
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Theory(Timeout = Tope)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CP_FIS_121_500_y_503_son_no_se_sabe_nunca_no_disponible(bool es503)
    {
        using var e = new Escenario();
        e.Falso.Encolar(es503 ? ComportamientoDelFalso.NoDisponible() : ComportamientoDelFalso.Interno(conTimbre: false));

        var r = Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await e.TimbrarAsync());

        Assert.False(r.RequiereAtencion);
        Assert.Equal(0, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_122_needs_reconciliation_no_se_sabe_y_nunca_post()
    {
        using var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.Reconciliacion());
        Assert.Equal("inv_000001", (await e.TimbrarAsync()).ProveedorDocumentoId);

        e.Reloj.Avanzar(TimeSpan.FromHours(90));
        var r = Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await e.TimbrarAsync(id: "inv_000001", primerEnvio: Inicio));

        Assert.False(r.RequiereAtencion);
        Assert.Equal(1, e.Posts);
        Assert.Equal(0, e.Falso.Timbres);
    }

    /// <summary>Respuesta perdida con timbre y 150 documentos más con folios que contienen el buscado: el buscado queda en la segunda página (orden del falso: el más nuevo primero).</summary>
    private static async Task<Escenario> ConClaveVencidaAsync(int otros)
    {
        var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.CorteDeConexion(conTimbre: true));
        Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await e.TimbrarAsync());
        for (var i = 0; i < otros; i++)
        {
            await e.AltaDirectaAsync("1001" + i.ToString("D3", CultureInfo.InvariantCulture), "otra-" + i.ToString(CultureInfo.InvariantCulture));
        }

        e.Reloj.Avanzar(TimeSpan.FromHours(72));
        return e;
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_123_clave_vencida_sin_id_busca_en_todas_las_paginas_sin_post_y_lo_encuentra_en_la_segunda()
    {
        using var e = await ConClaveVencidaAsync(150);
        var posts = e.Posts;

        var r = await e.TimbrarAsync(primerEnvio: Inicio);

        Assert.IsType<ResultadoDeTimbrado.Timbrado>(r);
        Assert.Equal("inv_000001", r.ProveedorDocumentoId);
        Assert.Equal(posts, e.Posts);
        var paginas = e.Espia.Vistas.Where(v => v.Uri.StartsWith("https://cfdi.prueba.invalid/v1/invoices?", StringComparison.Ordinal)).Select(v => v.Uri).ToList();
        Assert.Equal(
            ["https://cfdi.prueba.invalid/v1/invoices?serie=FX&q=1001&limit=100&page=1", "https://cfdi.prueba.invalid/v1/invoices?serie=FX&q=1001&limit=100&page=2"],
            paginas);
        Assert.Equal(151, e.Falso.Timbres);
    }

    // Sobre real del sandbox (2026-12-12): {object, data, has_more}. Sin has_more, sigue mientras la página venga llena.
    [Theory(Timeout = Tope)]
    [InlineData(0, ",\"has_more\":false", 1)]
    [InlineData(0, ",\"has_more\":true", 2)]
    [InlineData(100, ",\"has_more\":false", 1)]
    [InlineData(100, "", 2)]
    [InlineData(99, "", 1)]
    public async Task CP_FIS_123_el_sobre_real_del_listado_manda_con_has_more(int renglones, string hayMas, int paginasPedidas)
    {
        using var e = new Escenario();
        e.Reloj.Avanzar(TimeSpan.FromHours(73));
        var datos = string.Join(',', Enumerable.Range(1, renglones).Select(i => $$"""{"id":"inv_{{i}}","status":"valid"}"""));
        var primera = $$"""{"object":"list","data":[{{datos}}]{{hayMas}}}""";
        var pedidas = 0;
        e.Espia.Reescribir = _ => ++pedidas == 1 ? primera : """{"object":"list","data":[],"has_more":false}""";

        var r = Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await e.TimbrarAsync(primerEnvio: Inicio));

        Assert.Equal((true, ConsultaAntesDeReenviar.MotivoClaveVencida), (r.RequiereAtencion, r.Motivo));
        Assert.Equal(paginasPedidas, e.Espia.Vistas.Count);
        Assert.Equal(0, e.Posts);
    }

    // Sobre completo del sandbox (2026-12-12), solo con los campos que lee RecursoDelProveedor.Leer; datos ficticios. Pendiente de dato del proveedor: paginación por page o cursor y orden.
    private static string Sobre(string uuid, string hayMas) =>
        "{\"object\":\"list\",\"data\":[{\"id\":\"inv_000001\",\"status\":\"stamped\",\"livemode\":false,\"serie\":\"FX\",\"folioText\":\"1001\","
        + "\"receiver\":{\"rfc\":\"XAXX010101000\"},\"total\":2417.63,\"uuid\":\"" + uuid + "\",\"needsReconciliation\":false}]" + hayMas + "}";

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_123b_sobre_completo_con_has_more_false_resuelve_la_busqueda_por_id_y_la_prueba_de_conexion_es_correcta()
    {
        using var e = await ConClaveVencidaAsync(0);
        var posts = e.Posts;
        var pedidas = 0;
        e.Espia.Reescribir = t => ++pedidas == 1 ? Sobre("11111111-2222-3333-4444-555555555555", ",\"has_more\":false") : t;

        var r = await e.TimbrarAsync(primerEnvio: Inicio);

        Assert.IsType<ResultadoDeTimbrado.Timbrado>(r);
        Assert.Equal("inv_000001", r.ProveedorDocumentoId);
        Assert.Equal(posts, e.Posts);

        using var otro = new Escenario();
        otro.Espia.Reescribir = _ => Sobre("11111111-2222-3333-4444-555555555555", ",\"has_more\":false");
        Assert.IsType<ResultadoDePrueba.Correcta>(await otro.Protegido.ProbarAsync(CancellationToken.None));
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_123c_consulta_por_uuid_sin_coincidencia_con_has_more_true_es_incierta_y_con_false_no_existe()
    {
        const string Otro = "99999999-8888-7777-6666-555555555555";
        using var e = new Escenario();
        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await e.TimbrarAsync());
        var uuid = e.Falso.Facturas.Single().Uuid!;
        var datos = new DatosDeConsulta(uuid, "EKU9003173C9", Rfc, 2417.63m, AmbientesFiscales.Pruebas);
        var solicitud = new SolicitudDeCancelacion(uuid, "EKU9003173C9", Rfc, 2417.63m, "02", null, AmbientesFiscales.Pruebas, Referencia, 1);

        e.Espia.Reescribir = _ => Sobre(Otro, ",\"has_more\":true");
        Assert.IsType<ResultadoDeEstado.NoSeSabe>(await e.Protegido.ConsultarEstadoAsync(datos, CancellationToken.None));
        Assert.IsType<ResultadoDeDescarga.NoSeSabe>(await e.Protegido.DescargarAsync(uuid, TipoDeArchivo.Xml, CancellationToken.None));
        Assert.IsType<ResultadoDeCancelacion.NoSeSabe>(await e.Protegido.CancelarAsync(solicitud, CancellationToken.None));

        e.Espia.Reescribir = _ => Sobre(Otro, ",\"has_more\":false");
        Assert.IsType<ResultadoDeEstado.NoEncontrado>(await e.Protegido.ConsultarEstadoAsync(datos, CancellationToken.None));
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_123d_consulta_por_uuid_sin_has_more_se_comporta_como_antes()
    {
        const string Otro = "99999999-8888-7777-6666-555555555555";
        using var e = new Escenario();
        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await e.TimbrarAsync());
        var uuid = e.Falso.Facturas.Single().Uuid!;
        var datos = new DatosDeConsulta(uuid, "EKU9003173C9", Rfc, 2417.63m, AmbientesFiscales.Pruebas);

        e.Espia.Reescribir = _ => Sobre(Otro, string.Empty);
        Assert.IsType<ResultadoDeEstado.NoEncontrado>(await e.Protegido.ConsultarEstadoAsync(datos, CancellationToken.None));
        e.Espia.Reescribir = _ => Sobre(uuid, string.Empty);
        Assert.IsType<ResultadoDeEstado.Vigente>(await e.Protegido.ConsultarEstadoAsync(datos, CancellationToken.None));
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_124_sin_coincidencia_o_con_dos_pide_atencion_y_cortada_no_se_sabe_sin_atencion()
    {
        using (var e = new Escenario())
        {
            e.Reloj.Avanzar(TimeSpan.FromHours(73));
            var r = Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await e.TimbrarAsync(primerEnvio: Inicio));
            Assert.Equal((true, ConsultaAntesDeReenviar.MotivoClaveVencida), (r.RequiereAtencion, r.Motivo));
            Assert.Equal(0, e.Posts);
        }

        using (var e = new Escenario())
        {
            await e.AltaDirectaAsync("1001", "a");
            await e.AltaDirectaAsync("1001", "b");
            e.Reloj.Avanzar(TimeSpan.FromHours(73));
            var r = Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await e.TimbrarAsync(primerEnvio: Inicio));
            Assert.Equal((true, ConsultaAntesDeReenviar.MotivoPosibleDuplicado), (r.RequiereAtencion, r.Motivo));
        }

        using (var e = await ConClaveVencidaAsync(150))
        {
            e.Falso.FallarListadoEnPagina(2);
            var r = Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await e.TimbrarAsync(primerEnvio: Inicio));
            Assert.False(r.RequiereAtencion);
            Assert.Null(r.ProveedorDocumentoId);
            Assert.Equal(0, e.Posts - 151);
        }
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_125_el_timbre_de_otro_certificador_se_acepta()
    {
        using var e = new Escenario();
        e.Falso.Certificador = "PAC-FICTICIO-B";

        var r = Assert.IsType<ResultadoDeTimbrado.Timbrado>(await e.TimbrarAsync());

        Assert.Contains("PAC-FICTICIO-B", Encoding.UTF8.GetString(r.Xml.Span), StringComparison.Ordinal);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_129_cancelacion_aceptada_pendiente_y_rechazada_sin_cobrar_dos_veces()
    {
        using var e = new Escenario();
        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await e.TimbrarAsync());
        var uuid = e.Falso.Facturas.Single().Uuid!;
        var solicitud = new SolicitudDeCancelacion(uuid, "EKU9003173C9", Rfc, 2417.63m, "02", null, AmbientesFiscales.Pruebas, Referencia, 1);

        var cancelado = Assert.IsType<ResultadoDeCancelacion.Cancelado>(await e.Protegido.CancelarAsync(solicitud, CancellationToken.None));
        Assert.Contains("Motivo=\"02\"", Encoding.UTF8.GetString(cancelado.Acuse.Span), StringComparison.Ordinal);
        Assert.IsType<ResultadoDeCancelacion.Cancelado>(await e.Protegido.CancelarAsync(solicitud, CancellationToken.None));
        Assert.Equal(1, e.Falso.CancelacionesCobradas);
        Assert.All(e.Espia.Vistas.Where(v => v.Metodo == "POST" && v.Uri.EndsWith("/cancel", StringComparison.Ordinal)), v => Assert.Equal(AdaptadorDeCfdiExpress.ClaveDeCancelacion(Referencia, 1), v.Clave));

        using var otro = new Escenario();
        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await otro.TimbrarAsync());
        var segundo = solicitud with { Uuid = otro.Falso.Facturas.Single().Uuid! };
        otro.Falso.Encolar(ComportamientoDelFalso.CancelacionEnEspera());
        Assert.IsType<ResultadoDeCancelacion.EnProceso>(await otro.Protegido.CancelarAsync(segundo, CancellationToken.None));
        Assert.IsType<ResultadoDeEstado.CancelacionEnProceso>(
            await otro.Protegido.ConsultarEstadoAsync(new DatosDeConsulta(segundo.Uuid, segundo.EmisorRfc, Rfc, 2417.63m, AmbientesFiscales.Pruebas), CancellationToken.None));

        using var tercero = new Escenario();
        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await tercero.TimbrarAsync());
        tercero.Falso.Encolar(ComportamientoDelFalso.CancelacionNegada("NoCancelable", "Tiene relacionados."));
        var negada = Assert.IsType<ResultadoDeCancelacion.Rechazada>(
            await tercero.Protegido.CancelarAsync(solicitud with { Uuid = tercero.Falso.Facturas.Single().Uuid! }, CancellationToken.None));
        Assert.Equal(("NoCancelable", "Tiene relacionados."), (negada.Codigo, negada.Mensaje));
        Assert.Equal(0, tercero.Falso.CancelacionesCobradas);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_130_livemode_ajeno_u_otra_serie_y_folio_pide_atencion()
    {
        using (var e = new Escenario())
        {
            e.Espia.Reescribir = t => t.Replace("\"livemode\":false", "\"livemode\":true", StringComparison.Ordinal);
            var r = Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await e.TimbrarAsync());
            Assert.Equal((true, ClasificadorDeRespuestas.MotivoNoReconocido), (r.RequiereAtencion, r.Motivo));
        }

        using (var e = new Escenario(new ComprobanteBuscado("FX", "1002", Rfc, 2417.63m)))
        {
            var r = Assert.IsType<ResultadoDeTimbrado.NoSeSabe>(await e.TimbrarAsync());
            Assert.True(r.RequiereAtencion);
            Assert.Equal(0, e.Espia.Vistas.Count(v => v.Uri.Contains("/files/", StringComparison.Ordinal)));
        }
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_131_liga_vencida_se_consulta_otra_vez_el_recurso_y_se_descarga()
    {
        using var e = new Escenario();
        e.Espia.AntesDeDescargar = () => e.Reloj.Avanzar(TimeSpan.FromMinutes(16));

        var r = await e.TimbrarAsync();

        Assert.IsType<ResultadoDeTimbrado.Timbrado>(r);
        Assert.Equal(2, e.Espia.Vistas.Count(v => v.Uri.Contains("/files/", StringComparison.Ordinal)));
        Assert.Equal(1, e.Falso.Peticiones.Count(p => p == "GET /v1/invoices/inv_000001"));
    }

    [Fact(Timeout = Tope)]
    public async Task Un_id_de_mas_de_64_caracteres_se_devuelve_y_deja_aviso_con_su_largo_sin_el_id()
    {
        using var e = new Escenario();
        var largo = "inv_" + new string('7', 66);
        e.Espia.Reescribir = t => t.Replace("inv_000001", largo, StringComparison.Ordinal);
        e.Falso.Encolar(ComportamientoDelFalso.EnProceso());

        var r = await e.TimbrarAsync();

        Assert.Equal(largo, r.ProveedorDocumentoId);
        var aviso = Assert.Single(e.Registro.Lineas, l => l.StartsWith("Warning", StringComparison.Ordinal));
        Assert.Contains("70 caracteres", aviso, StringComparison.Ordinal);
        Assert.DoesNotContain(largo, aviso, StringComparison.Ordinal);
    }

    [Fact(Timeout = Tope)]
    public async Task Probar_descargar_y_buscar_por_referencia()
    {
        using var e = new Escenario();
        Assert.IsType<ResultadoDePrueba.Correcta>(await e.Protegido.ProbarAsync(CancellationToken.None));
        Assert.IsType<ResultadoDeBusqueda.NoAdmitido>(await e.Protegido.BuscarAsync(Referencia, CancellationToken.None));
        Assert.IsType<ResultadoDeTimbrado.Timbrado>(await e.TimbrarAsync());
        var uuid = e.Falso.Facturas.Single().Uuid!;
        Assert.IsType<ResultadoDeDescarga.Archivo>(await e.Protegido.DescargarAsync(uuid, TipoDeArchivo.Xml, CancellationToken.None));
        Assert.IsType<ResultadoDeDescarga.NoExiste>(await e.Protegido.DescargarAsync("00000000-0000-0000-0000-000000000000", TipoDeArchivo.Xml, CancellationToken.None));
        Assert.Equal("v1/invoices?limit=1", e.Espia.Vistas[0].Uri["https://cfdi.prueba.invalid/".Length..]);
        Assert.Equal(
            (false, false, false, false),
            (e.Adaptador.Capacidades.SellaElEmisor, e.Adaptador.Capacidades.ConsultaPorReferencia, e.Adaptador.Capacidades.RechazoDefinitivo, e.Adaptador.Capacidades.DescuentoPorConcepto));
        Assert.Equal("cfdiexpress", e.Adaptador.Clave);
    }

    // ---------- apoyos ----------

    private sealed class GuardadoFijo(Func<ComprobanteBuscado?> valor) : IComprobanteGuardado
    {
        public Task<ComprobanteBuscado?> LeerAsync(ReferenciaDeEnvio referencia, CancellationToken cancelacion) => Task.FromResult(valor());
    }

    internal sealed record Vista(string Metodo, string Uri, string? Autorizacion, string? Clave);

    /// <summary>Ve cada petición antes que el falso; puede fallar antes de abrir, mover el reloj antes de una descarga o reescribir el cuerpo de la respuesta.</summary>
    internal sealed class Espia(RelojManual reloj) : DelegatingHandler
    {
        private readonly ConcurrentQueue<Vista> _vistas = new();
        private bool _movido;

        public bool FallarAntesDeAbrir { get; set; }

        public Action? AntesDeDescargar { get; set; }

        public Func<string, string>? Reescribir { get; set; }

        public IReadOnlyList<Vista> Vistas => [.. _vistas];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _vistas.Enqueue(new Vista(
                request.Method.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("Idempotency-Key", out var v) ? v.Single() : null));
            if (FallarAntesDeAbrir)
            {
                throw new HttpRequestException(HttpRequestError.ConnectionError, "Conexión rechazada (espía).");
            }

            if (request.RequestUri.AbsolutePath.StartsWith("/files/", StringComparison.Ordinal) && AntesDeDescargar is { } mover && !_movido)
            {
                _movido = true;
                mover();
            }

            var respuesta = await base.SendAsync(request, cancellationToken);
            if (Reescribir is { } f && respuesta.Content.Headers.ContentType?.MediaType == "application/json")
            {
                var texto = f(await respuesta.Content.ReadAsStringAsync(cancellationToken));
                var nueva = new HttpResponseMessage(respuesta.StatusCode) { Content = new StringContent(texto, Encoding.UTF8, "application/json") };
                foreach (var h in respuesta.Headers)
                {
                    nueva.Headers.TryAddWithoutValidation(h.Key, h.Value);
                }

                respuesta.Dispose();
                return nueva;
            }

            _ = reloj;
            return respuesta;
        }
    }

    internal sealed class RegistroEspia : ILogger<AdaptadorDeCfdiExpress>
    {
        private readonly ConcurrentQueue<string> _lineas = new();

        public IReadOnlyList<string> Lineas => [.. _lineas];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _lineas.Enqueue(logLevel + " " + formatter(state, exception));
    }
}
