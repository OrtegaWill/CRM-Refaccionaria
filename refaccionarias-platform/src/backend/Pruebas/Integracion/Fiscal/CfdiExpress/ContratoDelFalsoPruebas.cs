using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress.Falso;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress;

/// <summary>
/// Contrato del falso del proveedor (IT-414, FX1), con literales propios (L4): cada prueba afirma una fila de SPEC-FIS-002
/// §6.2, §6.2.1, §6.3, §6.7 o §6.9 (R1 a R10 de las respuestas escritas del proveedor) y nombra el CP-FIS que respalda.
/// Todo el tiempo es el del reloj manual; ninguna prueba espera de verdad. Ningún dato es real: el RFC es el público
/// de pruebas del SAT y las llaves se generan al correr.
/// </summary>
public sealed class ContratoDelFalsoPruebas
{
    private const int Tope = 30_000;
    private const string RfcDePruebas = "EKU9003173C9";
    private static readonly DateTimeOffset Inicio = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private sealed class Escenario : IDisposable
    {
        private readonly HttpClient _http;

        public Escenario(OpcionesDelFalso? opciones = null)
        {
            Reloj = new RelojManual(Inicio);
            Falso = new FalsoDeCfdiExpress(Reloj, opciones ?? new OpcionesDelFalso { CalcularTotal = _ => 116.00m });
            _http = new HttpClient(Falso, disposeHandler: false) { BaseAddress = new Uri("https://falso.invalid") };
        }

        public RelojManual Reloj { get; }

        public FalsoDeCfdiExpress Falso { get; }

        public string Llave { get; } = "sk_test_" + Guid.NewGuid().ToString("N");

        public Task<HttpResponseMessage> EnviarAsync(HttpMethod metodo, string ruta, string? cuerpo = null, string? clave = null, string? llave = "", string? espacio = null)
        {
            var s = new HttpRequestMessage(metodo, ruta);
            llave = llave == string.Empty ? Llave : llave;
            if (llave is not null) { s.Headers.TryAddWithoutValidation("Authorization", "Bearer " + llave); }
            if (clave is not null) { s.Headers.TryAddWithoutValidation("Idempotency-Key", clave); }
            if (espacio is not null) { s.Headers.TryAddWithoutValidation("x-account-id", espacio); }
            if (cuerpo is not null) { s.Content = new StringContent(cuerpo, Encoding.UTF8, "application/json"); }
            return _http.SendAsync(s);
        }

        public Task<HttpResponseMessage> AltaAsync(string clave, string? cuerpo = null, string? llave = "") =>
            EnviarAsync(HttpMethod.Post, "/v1/invoices", cuerpo ?? Alta(), clave, llave);

        public Task<HttpResponseMessage> ConsultarAsync(string ruta) => EnviarAsync(HttpMethod.Get, ruta);

        public Task<HttpResponseMessage> CancelarAsync(string id, string clave, string motivo = "02") =>
            EnviarAsync(HttpMethod.Post, $"/v1/invoices/{id}/cancel", $"{{\"motivo\":\"{motivo}\"}}", clave);

        public void Dispose() => _http.Dispose();
    }

    private static string Alta(string folio = "1", string serie = "PRB", string? fecha = null, string extra = "") =>
        "{\"serie\":\"" + serie + "\",\"folio\":\"" + folio + "\","
        + (fecha is null ? string.Empty : "\"fecha\":\"" + fecha + "\",")
        + "\"receiver\":{\"rfc\":\"" + RfcDePruebas + "\"},\"lineDecimals\":2,"
        + extra + "\"items\":[{\"quantity\":2,\"unitPrice\":50}]}";

    private static async Task<JsonNode> CuerpoAsync(HttpResponseMessage r) => JsonNode.Parse(await r.Content.ReadAsStringAsync())!;

    private static bool Replayed(HttpResponseMessage r) => r.Headers.TryGetValues("Idempotency-Replayed", out var v) && v.Contains("true");

    // ---------- R7: credencial ----------

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_108_R7_sin_bearer_o_con_prefijo_ajeno_da_401_y_espacio_ajeno_403()
    {
        using var e = new Escenario(new OpcionesDelFalso { EspaciosPropios = new HashSet<string> { "espacio-propio" } });
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.EnviarAsync(HttpMethod.Get, "/v1/invoices?limit=1", llave: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.EnviarAsync(HttpMethod.Get, "/v1/invoices?limit=1", llave: "pk_" + Guid.NewGuid().ToString("N"))).StatusCode);
        var ajeno = await e.EnviarAsync(HttpMethod.Get, "/v1/invoices?limit=1", espacio: "espacio-ajeno");
        Assert.Equal(HttpStatusCode.Forbidden, ajeno.StatusCode);
        Assert.Equal("forbidden", (string?)(await CuerpoAsync(ajeno))["error"]!["code"]);
        Assert.Equal(HttpStatusCode.OK, (await e.EnviarAsync(HttpMethod.Get, "/v1/invoices?limit=1", espacio: "espacio-propio")).StatusCode);
        Assert.Equal(0, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_108_R7_sin_saldo_da_402_y_no_timbra()
    {
        using var e = new Escenario();
        e.Falso.QuitarSaldo();
        var r = await e.AltaAsync("clave-sin-saldo");
        Assert.Equal(HttpStatusCode.PaymentRequired, r.StatusCode);
        Assert.Equal("insufficient_credits", (string?)(await CuerpoAsync(r))["error"]!["code"]);
        Assert.Equal(0, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_130_R7_el_prefijo_de_la_llave_fija_livemode_y_cada_modo_ve_solo_lo_suyo()
    {
        using var e = new Escenario();
        var real = "sk_live_" + Guid.NewGuid().ToString("N");
        var prueba = await CuerpoAsync(await e.AltaAsync("clave-prueba"));
        var vivo = await CuerpoAsync(await e.AltaAsync("clave-viva", llave: real));
        Assert.False((bool)prueba["livemode"]!);
        Assert.True((bool)vivo["livemode"]!);
        var ajeno = await e.EnviarAsync(HttpMethod.Get, "/v1/invoices/" + (string?)vivo["id"]);
        Assert.Equal(HttpStatusCode.NotFound, ajeno.StatusCode);
        var lista = await CuerpoAsync(await e.ConsultarAsync("/v1/invoices"));
        Assert.Single(lista["data"]!.AsArray());
    }

    // ---------- R1: idempotencia ----------

    [Theory(Timeout = Tope)]
    [InlineData(null, HttpStatusCode.BadRequest)]
    [InlineData("", HttpStatusCode.BadRequest)]
    [InlineData("X", HttpStatusCode.Created)]
    public async Task R1_la_clave_es_obligatoria_de_1_a_255(string? clave, HttpStatusCode esperado)
    {
        using var e = new Escenario();
        var r = await e.EnviarAsync(HttpMethod.Post, "/v1/invoices", Alta(), clave);
        Assert.Equal(esperado, r.StatusCode);
        if (esperado == HttpStatusCode.BadRequest) { Assert.Equal("validation_error", (string?)(await CuerpoAsync(r))["error"]!["code"]); }
    }

    [Fact(Timeout = Tope)]
    public async Task R1_la_clave_de_255_pasa_y_la_de_256_no()
    {
        using var e = new Escenario();
        Assert.Equal(HttpStatusCode.Created, (await e.AltaAsync(new string('k', 255))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.AltaAsync(new string('k', 256), Alta("2"))).StatusCode);
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_118_R1_misma_clave_y_mismo_cuerpo_devuelve_la_original_con_Replayed_y_un_solo_timbre()
    {
        using var e = new Escenario();
        var primera = await e.AltaAsync("clave-repetida");
        var original = await CuerpoAsync(primera);
        var segunda = await e.AltaAsync("clave-repetida");
        Assert.Equal(HttpStatusCode.Created, primera.StatusCode);
        Assert.False(Replayed(primera));
        Assert.Equal(HttpStatusCode.Created, segunda.StatusCode);
        Assert.True(Replayed(segunda));
        var repetida = await CuerpoAsync(segunda);
        Assert.Equal((string?)original["id"], (string?)repetida["id"]);
        Assert.Equal((string?)original["uuid"], (string?)repetida["uuid"]);
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_120_R1_misma_clave_con_otro_cuerpo_da_422_idempotency_key_reuse_sin_timbre_nuevo()
    {
        using var e = new Escenario();
        await e.AltaAsync("clave-reusada");
        var r = await e.AltaAsync("clave-reusada", Alta("2"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Equal("idempotency_key_reuse", (string?)(await CuerpoAsync(r))["error"]!["code"]);
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_119_R1_con_la_alta_en_proceso_la_misma_clave_da_409_request_in_flight_y_al_liberar_hay_un_timbre()
    {
        using var e = new Escenario();
        var compuerta = e.Falso.Retener();
        var primera = e.AltaAsync("clave-en-vuelo");
        await compuerta.EntroAsync;
        var choque = await e.AltaAsync("clave-en-vuelo");
        Assert.Equal(HttpStatusCode.Conflict, choque.StatusCode);
        Assert.Equal("request_in_flight", (string?)(await CuerpoAsync(choque))["error"]!["code"]);
        Assert.Equal(0, e.Falso.Timbres);
        compuerta.Liberar();
        Assert.Equal(HttpStatusCode.Created, (await primera).StatusCode);
        Assert.Equal(1, e.Falso.Timbres);
        Assert.True(Replayed(await e.AltaAsync("clave-en-vuelo")));
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_123_R1_la_clave_dura_72_horas_desde_la_primera_peticion_y_vencida_se_olvida()
    {
        using var e = new Escenario();
        await e.AltaAsync("clave-vigente");
        e.Reloj.Avanzar(TimeSpan.FromHours(72) - TimeSpan.FromMinutes(1));
        Assert.True(Replayed(await e.AltaAsync("clave-vigente")));
        Assert.Equal(1, e.Falso.Timbres);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var vencida = await e.AltaAsync("clave-vigente");
        Assert.Equal(HttpStatusCode.Created, vencida.StatusCode);
        Assert.False(Replayed(vencida));
        Assert.Equal(2, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task R1_la_vigencia_de_la_clave_es_configurable()
    {
        using var e = new Escenario(new OpcionesDelFalso { VigenciaDeClave = TimeSpan.FromHours(80), CalcularTotal = _ => 116.00m });
        await e.AltaAsync("clave-larga");
        e.Reloj.Avanzar(TimeSpan.FromHours(79));
        Assert.True(Replayed(await e.AltaAsync("clave-larga")));
        e.Reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.False(Replayed(await e.AltaAsync("clave-larga")));
    }

    // ---------- R1, R2: estados y errores ----------

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_100_R1_201_stamped_trae_la_liga_del_xml_y_el_xml_trae_el_timbre()
    {
        using var e = new Escenario();
        var r = await e.AltaAsync("clave-timbrada");
        var c = await CuerpoAsync(r);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.Equal("stamped", (string?)c["status"]);
        Assert.False((bool)c["needsReconciliation"]!);
        Assert.Equal("ready", (string?)c["files"]!["status"]);
        var xml = await e.EnviarAsync(HttpMethod.Get, new Uri((string)c["files"]!["xmlUrl"]!).PathAndQuery, llave: null);
        var texto = await xml.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, xml.StatusCode);
        Assert.Contains("UUID=\"" + (string?)c["uuid"] + "\"", texto, StringComparison.Ordinal);
        Assert.Contains("Total=\"116.00\"", texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_117_R1_202_stamping_no_gasta_timbre_hasta_resolverse_y_se_consulta_por_id()
    {
        using var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.EnProceso());
        var r = await e.AltaAsync("clave-en-proceso");
        var id = (string)(await CuerpoAsync(r))["id"]!;
        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
        Assert.Equal("stamping", (string?)(await CuerpoAsync(await e.ConsultarAsync("/v1/invoices/" + id)))["status"]);
        Assert.Equal(0, e.Falso.Timbres);
        e.Falso.Resolver(id);
        var listo = await CuerpoAsync(await e.ConsultarAsync("/v1/invoices/" + id));
        Assert.Equal("stamped", (string?)listo["status"]);
        Assert.Equal(1, e.Falso.Timbres);
        Assert.Single(e.Falso.Facturas);
    }

    [Fact(Timeout = Tope)]
    public async Task R2_stamp_failed_trae_failure_code_y_detail_sin_timbre()
    {
        using var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.EnProceso());
        var id = (string)(await CuerpoAsync(await e.AltaAsync("clave-fallida")))["id"]!;
        e.Falso.ResolverComoFallido(id, "FALLA-DE-PRUEBA", "detalle de prueba");
        var c = await CuerpoAsync(await e.ConsultarAsync("/v1/invoices/" + id));
        Assert.Equal("stamp_failed", (string?)c["status"]);
        Assert.Equal("FALLA-DE-PRUEBA", (string?)c["failure"]!["code"]);
        Assert.Equal("detalle de prueba", (string?)c["failure"]!["detail"]);
        Assert.Equal(0, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task R2_400_validation_error_con_fecha_fuera_de_rango_y_sin_timbre()
    {
        using var e = new Escenario();
        var vieja = await e.AltaAsync("clave-fecha-vieja", Alta(fecha: "2026-12-03T10:00:00Z"));
        var cuerpo = await CuerpoAsync(vieja);
        Assert.Equal(HttpStatusCode.BadRequest, vieja.StatusCode);
        Assert.Equal("validation_error", (string?)cuerpo["error"]!["code"]);
        Assert.Equal("fecha_out_of_range", (string?)cuerpo["error"]!["subcode"]);
        Assert.Equal(HttpStatusCode.Created, (await e.AltaAsync("clave-fecha-buena", Alta("2", fecha: "2026-12-03T14:00:00Z"))).StatusCode);
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task R2_422_sat_rejected_lleva_el_codigo_en_el_detalle_y_la_repeticion_devuelve_la_misma()
    {
        using var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.SatRechazo("SAT-DE-PRUEBA-1", "texto de prueba"));
        var r = await e.AltaAsync("clave-rechazada");
        var cuerpo = await CuerpoAsync(r);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Equal("sat_rejected", (string?)cuerpo["error"]!["code"]);
        Assert.Contains("SAT-DE-PRUEBA-1", (string?)cuerpo["error"]!["detail"], StringComparison.Ordinal);
        var repetida = await e.AltaAsync("clave-rechazada");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetida.StatusCode);
        Assert.True(Replayed(repetida));
        Assert.Equal(0, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_116_R2_429_trae_Retry_After_no_procesa_y_el_reintento_con_la_misma_clave_timbra_una_vez()
    {
        using var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.Limite(17));
        var r = await e.AltaAsync("clave-limitada");
        Assert.Equal((HttpStatusCode)429, r.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(17), r.Headers.RetryAfter!.Delta);
        Assert.Equal("rate_limited", (string?)(await CuerpoAsync(r))["error"]!["code"]);
        Assert.Equal(0, e.Falso.Timbres);
        Assert.Empty(e.Falso.Facturas);
        var segundo = await e.AltaAsync("clave-limitada");
        Assert.Equal(HttpStatusCode.Created, segundo.StatusCode);
        Assert.False(Replayed(segundo));
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_121_R2_503_sin_timbre_se_reintenta_con_la_misma_clave_y_timbra_una_vez()
    {
        using var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.NoDisponible());
        var r = await e.AltaAsync("clave-503");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
        Assert.Equal("pac_unavailable", (string?)(await CuerpoAsync(r))["error"]!["code"]);
        Assert.Equal(0, e.Falso.Timbres);
        Assert.Equal(HttpStatusCode.Created, (await e.AltaAsync("clave-503")).StatusCode);
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_121_R2_R9_500_a_veces_si_timbro_y_la_repeticion_trae_el_mismo_documento_sin_otro_timbre()
    {
        using var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.Interno(conTimbre: true));
        var r = await e.AltaAsync("clave-500");
        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        Assert.Equal("internal_error", (string?)(await CuerpoAsync(r))["error"]!["code"]);
        Assert.Equal(1, e.Falso.Timbres);
        var repetida = await e.AltaAsync("clave-500");
        Assert.Equal(HttpStatusCode.Created, repetida.StatusCode);
        Assert.True(Replayed(repetida));
        Assert.Equal((string?)e.Falso.Facturas[0].Uuid, (string?)(await CuerpoAsync(repetida))["uuid"]);
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_121_R2_500_que_no_timbro_deja_reintentar_y_timbra_una_vez()
    {
        using var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.Interno(conTimbre: false));
        Assert.Equal(HttpStatusCode.InternalServerError, (await e.AltaAsync("clave-500-sin")).StatusCode);
        Assert.Equal(0, e.Falso.Timbres);
        Assert.Equal(HttpStatusCode.Created, (await e.AltaAsync("clave-500-sin")).StatusCode);
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Theory(Timeout = Tope)]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task CP_FIS_101_CP_FIS_110_el_corte_de_conexion_lanza_y_con_timbre_la_repeticion_lo_recupera(bool conTimbre, int timbres)
    {
        using var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.CorteDeConexion(conTimbre));
        await Assert.ThrowsAsync<HttpRequestException>(() => e.AltaAsync("clave-corte"));
        Assert.Equal(timbres, e.Falso.Timbres);
        var repetida = await e.AltaAsync("clave-corte");
        Assert.Equal(HttpStatusCode.Created, repetida.StatusCode);
        Assert.Equal(conTimbre, Replayed(repetida));
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_122_R2_needsReconciliation_se_mantiene_sin_timbre_hasta_que_la_prueba_lo_resuelve()
    {
        using var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.Reconciliacion());
        var inicial = await CuerpoAsync(await e.AltaAsync("clave-reconciliar"));
        var id = (string)inicial["id"]!;
        Assert.True((bool)inicial["needsReconciliation"]!);
        e.Reloj.Avanzar(TimeSpan.FromHours(30));
        var consulta = await CuerpoAsync(await e.ConsultarAsync("/v1/invoices/" + id));
        Assert.True((bool)consulta["needsReconciliation"]!);
        Assert.Equal(0, e.Falso.Timbres);
        e.Falso.Resolver(id);
        var listo = await CuerpoAsync(await e.ConsultarAsync("/v1/invoices/" + id));
        Assert.False((bool)listo["needsReconciliation"]!);
        Assert.Equal("stamped", (string?)listo["status"]);
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_125_R3_un_reintento_puede_completarse_con_el_otro_certificador_y_el_xml_lo_dice()
    {
        using var e = new Escenario();
        e.Falso.Encolar(ComportamientoDelFalso.EnProceso());
        var id = (string)(await CuerpoAsync(await e.AltaAsync("clave-dos-pac")))["id"]!;
        e.Falso.Certificador = "PAC-FICTICIO-B";
        e.Falso.Resolver(id);
        var xml = e.Falso.Facturas[0].Xml!;
        Assert.Contains("RfcProvCertif=\"PAC-FICTICIO-B\"", xml, StringComparison.Ordinal);
        Assert.Equal(1, e.Falso.Timbres);
    }

    // ---------- R9: límites ----------

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_116_R9_el_limite_por_minuto_y_por_llave_da_429_con_los_segundos_que_faltan_y_la_ventana_se_abre_con_el_reloj()
    {
        using var e = new Escenario(new OpcionesDelFalso { PeticionesPorMinuto = 3, CalcularTotal = _ => 116.00m });
        for (var i = 0; i < 3; i++) { Assert.Equal(HttpStatusCode.OK, (await e.ConsultarAsync("/v1/invoices?limit=1")).StatusCode); }
        var cuarta = await e.ConsultarAsync("/v1/invoices?limit=1");
        Assert.Equal((HttpStatusCode)429, cuarta.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(60), cuarta.Headers.RetryAfter!.Delta);
        e.Reloj.Avanzar(TimeSpan.FromSeconds(20));
        Assert.Equal(TimeSpan.FromSeconds(40), (await e.ConsultarAsync("/v1/invoices?limit=1")).Headers.RetryAfter!.Delta);
        var otraLlave = await e.EnviarAsync(HttpMethod.Get, "/v1/invoices?limit=1", llave: "sk_test_" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.OK, otraLlave.StatusCode);
        e.Reloj.Avanzar(TimeSpan.FromSeconds(40));
        Assert.Equal(HttpStatusCode.OK, (await e.ConsultarAsync("/v1/invoices?limit=1")).StatusCode);
    }

    [Theory(Timeout = Tope)]
    [InlineData("{\"items\":[]}")]
    [InlineData("{\"items\":[{\"quantity\":0,\"unitPrice\":10}]}")]
    [InlineData("{\"items\":[{\"quantity\":1,\"unitPrice\":0}]}")]
    [InlineData("{\"items\":[{\"quantity\":-1,\"unitPrice\":10}]}")]
    [InlineData("{\"lineDecimals\":3,\"items\":[{\"quantity\":1,\"unitPrice\":10}]}")]
    [InlineData("no es json")]
    public async Task CP_FIS_127_R5_la_vista_previa_y_el_alta_rechazan_el_cuerpo_invalido_sin_timbrar(string cuerpo)
    {
        using var e = new Escenario();
        var previa = await e.EnviarAsync(HttpMethod.Post, "/v1/invoices/preview", cuerpo);
        Assert.Equal(HttpStatusCode.BadRequest, previa.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.AltaAsync("clave-invalida", cuerpo)).StatusCode);
        Assert.Equal(0, e.Falso.Timbres);
        Assert.Empty(e.Falso.Facturas);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_128_R9_acepta_1000_conceptos_y_rechaza_1001()
    {
        using var e = new Escenario();
        static string Con(int n) => "{\"lineDecimals\":6,\"items\":[" + string.Join(',', Enumerable.Repeat("{\"quantity\":1,\"unitPrice\":0.5}", n)) + "]}";
        Assert.Equal(HttpStatusCode.Created, (await e.AltaAsync("clave-mil", Con(1000))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.AltaAsync("clave-mil-uno", Con(1001))).StatusCode);
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_127_R8_la_vista_previa_valida_sin_timbrar_ni_guardar()
    {
        using var e = new Escenario();
        var r = await e.EnviarAsync(HttpMethod.Post, "/v1/invoices/preview", Alta());
        var cuerpo = await CuerpoAsync(r);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(116.00m, (decimal)cuerpo["total"]!);
        Assert.Equal(0, e.Falso.Timbres);
        Assert.Empty(e.Falso.Facturas);
    }

    // ---------- R4: consulta ----------

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_123_R4_el_listado_pagina_a_100_y_el_documento_buscado_aparece_en_la_segunda_pagina()
    {
        using var e = new Escenario();
        for (var i = 1; i <= 150; i++) { await e.AltaAsync("clave-" + i, Alta(i.ToString(System.Globalization.CultureInfo.InvariantCulture))); }
        Assert.Equal(10, (await CuerpoAsync(await e.ConsultarAsync("/v1/invoices")))["data"]!.AsArray().Count);
        var primera = await CuerpoAsync(await e.ConsultarAsync("/v1/invoices?serie=PRB&limit=100"));
        var segunda = await CuerpoAsync(await e.ConsultarAsync("/v1/invoices?serie=PRB&limit=100&page=2"));
        Assert.Equal(100, primera["data"]!.AsArray().Count);
        Assert.Equal(["object", "data", "has_more"], primera.AsObject().Select(p => p.Key));
        Assert.Equal("list", (string?)primera["object"]);
        Assert.True((bool)primera["has_more"]!);
        Assert.Equal(50, segunda["data"]!.AsArray().Count);
        Assert.False((bool)segunda["has_more"]!);
        Assert.Equal(100, (await CuerpoAsync(await e.ConsultarAsync("/v1/invoices?limit=500")))["data"]!.AsArray().Count);
        Assert.DoesNotContain(primera["data"]!.AsArray(), d => (string?)d!["folioText"] == "1");
        Assert.Contains(segunda["data"]!.AsArray(), d => (string?)d!["folioText"] == "1");
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ConsultarAsync("/v1/invoices?limit=0")).StatusCode);
        Assert.Equal(150, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_124_R4_filtra_por_serie_q_status_y_uuid_y_una_pagina_con_falla_no_pasa_por_lista_vacia()
    {
        using var e = new Escenario();
        await e.AltaAsync("c1", Alta("501", "AAA"));
        await e.AltaAsync("c2", Alta("502", "BBB"));
        e.Falso.Encolar(ComportamientoDelFalso.EnProceso());
        await e.AltaAsync("c3", Alta("503", "BBB"));
        static int Cuantos(JsonNode n) => n["data"]!.AsArray().Count;
        Assert.Equal(1, Cuantos(await CuerpoAsync(await e.ConsultarAsync("/v1/invoices?serie=AAA"))));
        Assert.Equal(2, Cuantos(await CuerpoAsync(await e.ConsultarAsync("/v1/invoices?serie=BBB"))));
        Assert.Equal(1, Cuantos(await CuerpoAsync(await e.ConsultarAsync("/v1/invoices?serie=BBB&q=503"))));
        Assert.Equal(3, Cuantos(await CuerpoAsync(await e.ConsultarAsync("/v1/invoices?q=" + RfcDePruebas))));
        Assert.Equal(1, Cuantos(await CuerpoAsync(await e.ConsultarAsync("/v1/invoices?status=stamping"))));
        Assert.Equal(2, Cuantos(await CuerpoAsync(await e.ConsultarAsync("/v1/invoices?status=stamped"))));
        var uuid = e.Falso.Facturas[0].Uuid;
        Assert.Equal(1, Cuantos(await CuerpoAsync(await e.ConsultarAsync("/v1/invoices?uuid=" + uuid))));
        e.Falso.FallarListadoEnPagina(2);
        Assert.Equal(HttpStatusCode.OK, (await e.ConsultarAsync("/v1/invoices?limit=1&page=1")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await e.ConsultarAsync("/v1/invoices?limit=1&page=2")).StatusCode);
    }

    // ---------- R6: cancelación ----------

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_129_R6_cancelacion_aceptada_da_202_cancelled_con_acuse_y_un_cobro_y_la_misma_clave_no_cobra_otro()
    {
        using var e = new Escenario();
        var id = (string)(await CuerpoAsync(await e.AltaAsync("clave-alta")))["id"]!;
        var r = await e.CancelarAsync(id, "clave-cancelar-1");
        var c = await CuerpoAsync(r);
        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
        Assert.Equal("cancelled", (string?)c["status"]);
        Assert.NotNull((string?)c["cancellation"]!["acuseUrl"]);
        Assert.Equal(1, e.Falso.CancelacionesCobradas);
        var repetida = await e.CancelarAsync(id, "clave-cancelar-1");
        Assert.True(Replayed(repetida));
        Assert.Equal(1, e.Falso.CancelacionesCobradas);
        var acuse = await e.EnviarAsync(HttpMethod.Get, new Uri((string)c["cancellation"]!["acuseUrl"]!).PathAndQuery, llave: null);
        Assert.Equal(HttpStatusCode.OK, acuse.StatusCode);
        Assert.Equal(1, e.Falso.Timbres);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_129_R6_cancel_pending_sin_acuse_hasta_resolverse_y_una_clave_nueva_cobra_otra_cancelacion()
    {
        using var e = new Escenario();
        var id = (string)(await CuerpoAsync(await e.AltaAsync("clave-alta")))["id"]!;
        e.Falso.Encolar(ComportamientoDelFalso.CancelacionEnEspera());
        var c = await CuerpoAsync(await e.CancelarAsync(id, "clave-c-1", "01"));
        Assert.Equal("cancel_pending", (string?)c["status"]);
        Assert.Null(c["cancellation"]);
        e.Falso.ResolverCancelacion(id);
        var resuelta = await CuerpoAsync(await e.ConsultarAsync("/v1/invoices/" + id));
        Assert.Equal("cancelled", (string?)resuelta["status"]);
        Assert.NotNull((string?)resuelta["cancellation"]!["acuseUrl"]);
        Assert.Equal(1, e.Falso.CancelacionesCobradas);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_129_R6_cancelacion_rechazada_da_422_con_satStatus_y_satMessage_sin_cobro()
    {
        using var e = new Escenario();
        var id = (string)(await CuerpoAsync(await e.AltaAsync("clave-alta")))["id"]!;
        e.Falso.Encolar(ComportamientoDelFalso.CancelacionNegada("ESTADO-DE-PRUEBA", "mensaje de prueba"));
        var r = await e.CancelarAsync(id, "clave-c-rechazada");
        var c = await CuerpoAsync(r);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Equal("sat_rejected", (string?)c["error"]!["code"]);
        Assert.Equal("ESTADO-DE-PRUEBA", (string?)c["error"]!["satStatus"]);
        Assert.Equal("mensaje de prueba", (string?)c["error"]!["satMessage"]);
        Assert.Equal(0, e.Falso.CancelacionesCobradas);
        Assert.Equal("stamped", e.Falso.Facturas[0].Estado);
    }

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_113_R6_respuesta_perdida_en_la_cancelacion_se_recupera_con_la_misma_clave_sin_segundo_cobro()
    {
        using var e = new Escenario();
        var id = (string)(await CuerpoAsync(await e.AltaAsync("clave-alta")))["id"]!;
        e.Falso.Encolar(ComportamientoDelFalso.CorteDeConexion(conTimbre: true));
        await Assert.ThrowsAsync<HttpRequestException>(() => e.CancelarAsync(id, "clave-c-perdida"));
        Assert.Equal(1, e.Falso.CancelacionesCobradas);
        var repetida = await e.CancelarAsync(id, "clave-c-perdida");
        Assert.Equal(HttpStatusCode.Accepted, repetida.StatusCode);
        Assert.True(Replayed(repetida));
        Assert.Equal(1, e.Falso.CancelacionesCobradas);
    }

    [Fact(Timeout = Tope)]
    public async Task R6_cancelar_exige_clave_motivo_de_01_a_04_y_un_documento_timbrado()
    {
        using var e = new Escenario();
        var id = (string)(await CuerpoAsync(await e.AltaAsync("clave-alta")))["id"]!;
        Assert.Equal(HttpStatusCode.BadRequest, (await e.EnviarAsync(HttpMethod.Post, $"/v1/invoices/{id}/cancel", "{\"motivo\":\"02\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.CancelarAsync(id, "clave-c-mala", "05")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await e.CancelarAsync("inv_999999", "clave-c-nada")).StatusCode);
        Assert.Equal(0, e.Falso.CancelacionesCobradas);
    }

    // ---------- R10: ligas firmadas ----------

    [Fact(Timeout = Tope)]
    public async Task CP_FIS_131_R10_la_liga_vive_15_minutos_y_vencida_se_consulta_otra_vez_el_recurso()
    {
        using var e = new Escenario();
        var c = await CuerpoAsync(await e.AltaAsync("clave-liga"));
        var id = (string)c["id"]!;
        static string Ruta(JsonNode n) => new Uri((string)n["files"]!["xmlUrl"]!).PathAndQuery;
        e.Reloj.Avanzar(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.OK, (await e.EnviarAsync(HttpMethod.Get, Ruta(c), llave: null)).StatusCode);
        e.Reloj.Avanzar(TimeSpan.FromSeconds(1));
        var vencida = await e.EnviarAsync(HttpMethod.Get, Ruta(c), llave: null);
        Assert.Equal(HttpStatusCode.Forbidden, vencida.StatusCode);
        var nueva = await CuerpoAsync(await e.ConsultarAsync("/v1/invoices/" + id));
        Assert.NotEqual(Ruta(c), Ruta(nueva));
        Assert.Equal(HttpStatusCode.OK, (await e.EnviarAsync(HttpMethod.Get, Ruta(nueva), llave: null)).StatusCode);
    }

    // ---------- el falso no abre nada fuera del proceso ----------

    [Fact(Timeout = Tope)]
    public async Task El_falso_no_lleva_ni_pide_secretos_las_llaves_de_prueba_se_generan_al_correr()
    {
        using var e = new Escenario();
        Assert.StartsWith("sk_test_", e.Llave, StringComparison.Ordinal);
        await e.AltaAsync("clave-peticiones");
        Assert.Equal(["POST /v1/invoices"], e.Falso.Peticiones);
    }
}
