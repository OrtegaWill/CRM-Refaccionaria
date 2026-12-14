using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Compartido;

namespace Plataforma.Pruebas.Integracion.Fiscal.CfdiExpress.Falso;

/// <summary>
/// Servidor HTTP falso del proveedor de timbrado (CFDI Express), en proceso, para pruebas (SPEC-FIS-002 §10, IT-414).
/// Reproduce solo lo confirmado por escrito (R1 a R10): rutas, códigos, encabezados y límites. No usa red, ni llaves
/// reales, ni reloj real. Lo que el proveedor no confirmó está marcado «pendiente de dato» y lo fija la prueba.
/// Nunca va en un paquete de producción: vive solo en el proyecto de integración.
/// </summary>
public sealed class FalsoDeCfdiExpress(IReloj reloj, OpcionesDelFalso? opciones = null) : HttpMessageHandler
{
    private const string PrefijoPrueba = "sk_test_";
    private const string PrefijoReal = "sk_live_";

    private readonly OpcionesDelFalso _o = opciones ?? new OpcionesDelFalso();
    private readonly object _candado = new();
    private readonly List<FacturaDelFalso> _facturas = [];
    private readonly List<string> _peticiones = [];
    private readonly Dictionary<(string Llave, string Clave), Entrada> _claves = [];
    private readonly Dictionary<string, Liga> _ligas = [];
    private readonly Dictionary<string, (DateTimeOffset Inicio, int Cuenta)> _ventanas = [];
    private readonly Queue<ComportamientoDelFalso> _guionDeEnvios = new();
    private readonly Queue<ComportamientoDelFalso> _guionDeCancelaciones = new();
    private readonly Queue<Compuerta> _compuertas = new();
    private readonly HashSet<int> _paginasConFalla = [];
    private bool _sinSaldo;

    /// <summary>Timbres gastados: uno por documento que llegó a <c>stamped</c>.</summary>
    public int Timbres { get; private set; }

    /// <summary>Cancelaciones cobradas: una por clave de cancelación aceptada (R6, RP).</summary>
    public int CancelacionesCobradas { get; private set; }

    /// <summary>Rutas de cada alta recibida, en orden (IT-592: la nota de crédito va a <c>/v1/credit_notes</c>).</summary>
    public List<string> RutasDeAlta { get; } = [];

    /// <summary>Como el sandbox (IT-590): tras cancelar, la misma clave de cancelación responde 400 <c>validation_error</c> en lugar de repetir.</summary>
    public bool CancelacionRepetidaCon400 { get; set; }

    /// <summary>Quién certifica el próximo timbre (R3: dos PAC, nombres ficticios).</summary>
    public string Certificador { get; set; } = "PAC-FICTICIO-A";

    public IReadOnlyList<FacturaDelFalso> Facturas
    {
        get { lock (_candado) { return [.. _facturas]; } }
    }

    /// <summary>Una línea «MÉTODO ruta» por petición recibida (sin cuerpos ni llaves).</summary>
    public IReadOnlyList<string> Peticiones
    {
        get { lock (_candado) { return [.. _peticiones]; } }
    }

    public void Encolar(ComportamientoDelFalso comportamiento)
    {
        lock (_candado)
        {
            var cola = comportamiento.Tipo is TipoDeComportamiento.CancelacionPendiente or TipoDeComportamiento.CancelacionRechazada
                ? _guionDeCancelaciones : _guionDeEnvios;
            cola.Enqueue(comportamiento);
        }
    }

    /// <summary>La cuenta se queda sin saldo de timbres: toda petición de timbrar o cancelar responde 402 (R7).</summary>
    public void QuitarSaldo() { lock (_candado) { _sinSaldo = true; } }

    /// <summary>La siguiente alta que llegue se queda dentro hasta que la prueba la libere (para 409 sin esperas reales).</summary>
    public Compuerta Retener()
    {
        var c = new Compuerta();
        lock (_candado) { _compuertas.Enqueue(c); }
        return c;
    }

    /// <summary>El listado falla con 503 al pedir esa página (paginación cortada a la mitad).</summary>
    public void FallarListadoEnPagina(int pagina) { lock (_candado) { _paginasConFalla.Add(pagina); } }

    /// <summary>Un documento en <c>stamping</c> (con o sin <c>needsReconciliation</c>) pasa a <c>stamped</c> y gasta su timbre.</summary>
    public void Resolver(string id)
    {
        lock (_candado)
        {
            var f = Buscar(id) ?? throw new InvalidOperationException("Documento inexistente en el falso.");
            f.NecesitaReconciliacion = false;
            if (f.Estado == "stamping") { Timbrar(f); }
        }
    }

    /// <summary>Un documento en <c>stamping</c> pasa a <c>stamp_failed</c> con <c>failure.code</c> y <c>failure.detail</c> (R2); no gasta timbre.</summary>
    public void ResolverComoFallido(string id, string codigo, string detalle)
    {
        lock (_candado)
        {
            var f = Buscar(id) ?? throw new InvalidOperationException("Documento inexistente en el falso.");
            f.NecesitaReconciliacion = false;
            f.Estado = "stamp_failed";
            f.CodigoDeFalla = codigo;
            f.DetalleDeFalla = detalle;
        }
    }

    /// <summary>Un documento en <c>cancel_pending</c> pasa a <c>cancelled</c> con acuse. Cuándo ocurre en la realidad: pendiente de dato (CE-10).</summary>
    public void ResolverCancelacion(string id)
    {
        lock (_candado)
        {
            var f = Buscar(id) ?? throw new InvalidOperationException("Documento inexistente en el falso.");
            f.Estado = "cancelled";
            f.TieneAcuse = true;
        }
    }

    /// <summary>Marcador de posición del total (ver <see cref="OpcionesDelFalso.CalcularTotal"/>): no es la regla del proveedor.</summary>
    internal static decimal TotalMarcador(JsonObject cuerpo)
    {
        decimal total = 0;
        foreach (var c in cuerpo["items"]!.AsArray())
        {
            total += c!["quantity"]!.GetValue<decimal>() * c["unitPrice"]!.GetValue<decimal>();
        }
        if (cuerpo["cartDiscount"] is JsonNode d) { total -= d.GetValue<decimal>(); }
        return Math.Round(total, 2, MidpointRounding.AwayFromZero);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var cuerpo = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var ruta = request.RequestUri!.AbsolutePath.TrimEnd('/');
        var consulta = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
        Compuerta? compuerta = null;
        HttpResponseMessage? respuesta;
        Entrada? entrada = null;
        string llave = string.Empty;

        lock (_candado)
        {
            _peticiones.Add($"{request.Method.Method} {ruta}");
            if (ruta.StartsWith("/files/", StringComparison.Ordinal))
            {
                return Descargar(ruta["/files/".Length..]);
            }

            respuesta = Autenticar(request, out llave) ?? Limitar(llave);
            if (respuesta is null)
            {
                respuesta = Despachar(request, ruta, consulta, cuerpo, llave, out entrada, out compuerta);
            }
        }

        if (respuesta is not null) { return respuesta; }

        // Fase en espera: el alta quedó «en proceso» y la prueba decide cuándo sigue.
        compuerta!.Entro.TrySetResult();
        await compuerta.Liberada.Task.WaitAsync(cancellationToken);
        lock (_candado) { return ProcesarAlta(entrada!, cuerpo, llave); }
    }

    // ---------- autenticación y límite (R7, R9) ----------

    private HttpResponseMessage? Autenticar(HttpRequestMessage request, out string llave)
    {
        llave = string.Empty;
        var auth = request.Headers.Authorization;
        if (auth is not { Scheme: "Bearer" } || string.IsNullOrEmpty(auth.Parameter)
            || !(auth.Parameter.StartsWith(PrefijoPrueba, StringComparison.Ordinal) || auth.Parameter.StartsWith(PrefijoReal, StringComparison.Ordinal)))
        {
            return Error(HttpStatusCode.Unauthorized, "unauthorized");
        }
        llave = auth.Parameter;
        if (request.Headers.TryGetValues("x-account-id", out var espacios) && !_o.EspaciosPropios.Contains(espacios.First()))
        {
            return Error(HttpStatusCode.Forbidden, "forbidden");
        }
        return null;
    }

    private HttpResponseMessage? Limitar(string llave)
    {
        var ahora = reloj.Ahora;
        (DateTimeOffset Inicio, int Cuenta) ventana = _ventanas.TryGetValue(llave, out var v) && ahora - v.Inicio < TimeSpan.FromMinutes(1) ? v : (ahora, 0);
        ventana.Cuenta++;
        _ventanas[llave] = ventana;
        if (ventana.Cuenta <= _o.PeticionesPorMinuto) { return null; }
        var espera = (int)Math.Ceiling((ventana.Inicio.AddMinutes(1) - ahora).TotalSeconds);
        return Limite429(espera);
    }

    // ---------- rutas ----------

    private HttpResponseMessage? Despachar(HttpRequestMessage s, string ruta, System.Collections.Specialized.NameValueCollection q,
        string cuerpo, string llave, out Entrada? entrada, out Compuerta? compuerta)
    {
        entrada = null;
        compuerta = null;
        var metodo = s.Method.Method;
        if (metodo == "GET" && ruta == "/v1/invoices") { return Listar(q, llave); }
        if (metodo == "GET" && ruta.StartsWith("/v1/invoices/", StringComparison.Ordinal) && ruta.Count(c => c == '/') == 3)
        {
            var f = Buscar(ruta["/v1/invoices/".Length..]);
            return f is null || f.EnModoReal != llave.StartsWith(PrefijoReal, StringComparison.Ordinal)
                ? Error(HttpStatusCode.NotFound, "not_found") : Json(HttpStatusCode.OK, Recurso(f));
        }
        if (metodo == "POST" && ruta == "/v1/invoices/preview") { return VistaPrevia(cuerpo); }
        if (metodo != "POST") { return Error(HttpStatusCode.NotFound, "not_found"); }

        var esAlta = ruta is "/v1/invoices" or "/v1/credit_notes";
        var esCancelacion = ruta.StartsWith("/v1/invoices/", StringComparison.Ordinal) && ruta.EndsWith("/cancel", StringComparison.Ordinal);
        if (!esAlta && !esCancelacion) { return Error(HttpStatusCode.NotFound, "not_found"); }

        // Idempotency-Key: obligatoria, de 1 a 255 caracteres (R1).
        if (!s.Headers.TryGetValues("Idempotency-Key", out var claves)
            || claves.First() is not { Length: >= 1 and <= 255 } clave)
        {
            return Error(HttpStatusCode.BadRequest, "validation_error");
        }
        if (_sinSaldo) { return Error(HttpStatusCode.PaymentRequired, "insufficient_credits"); }

        var identidad = ruta + "\n" + cuerpo;
        var ahora = reloj.Ahora;
        if (_claves.TryGetValue((llave, clave), out var previa) && ahora - previa.CreadaEn >= _o.VigenciaDeClave)
        {
            _claves.Remove((llave, clave));
            previa = null;
        }
        if (previa is not null && previa.EsCancelacion && CancelacionRepetidaCon400 && !previa.EnProceso)
        {
            return Error(HttpStatusCode.BadRequest, "validation_error");
        }
        if (previa is not null)
        {
            if (!string.Equals(previa.Identidad, identidad, StringComparison.Ordinal)) { return Error(HttpStatusCode.UnprocessableEntity, "idempotency_key_reuse"); }
            if (previa.EnProceso) { return Error(HttpStatusCode.Conflict, "request_in_flight"); }
            return Repetir(previa);
        }

        if (esAlta) { RutasDeAlta.Add(ruta); }
        entrada = new Entrada(clave, identidad, ahora) { EnProceso = true };
        _claves[(llave, clave)] = entrada;
        if (esCancelacion)
        {
            return Cancelar(entrada, ruta, cuerpo, llave);
        }
        if (_compuertas.Count > 0)
        {
            compuerta = _compuertas.Dequeue();
            return null;
        }
        return ProcesarAlta(entrada, cuerpo, llave);
    }

    private HttpResponseMessage Repetir(Entrada previa)
    {
        HttpResponseMessage r;
        if (previa.Respuesta is { } g)
        {
            r = Texto(g.Estado, g.Cuerpo);
        }
        else
        {
            // Resuelta sin respuesta guardada (500, 503 o corte con timbre): lo que existe es el documento.
            var f = Buscar(previa.IdDocumento!)!;
            r = Json(previa.EsCancelacion ? HttpStatusCode.Accepted : HttpStatusCode.Created, Recurso(f));
        }
        r.Headers.Add("Idempotency-Replayed", "true");
        return r;
    }

    // ---------- alta ----------

    private HttpResponseMessage ProcesarAlta(Entrada entrada, string cuerpo, string llave)
    {
        var invalido = Validar(cuerpo, out var json);
        if (invalido is not null) { return Registrar(entrada, invalido); }

        var comportamiento = _guionDeEnvios.Count > 0 ? _guionDeEnvios.Dequeue() : null;
        switch (comportamiento?.Tipo)
        {
            case TipoDeComportamiento.Limite429:
                Olvidar(entrada, llave);
                return Limite429(comportamiento.RetryAfterSegundos);
            case TipoDeComportamiento.SinSaldo402:
                Olvidar(entrada, llave);
                return Error(HttpStatusCode.PaymentRequired, "insufficient_credits");
            case TipoDeComportamiento.Validacion400:
                return Registrar(entrada, Error(HttpStatusCode.BadRequest, "validation_error", comportamiento.Codigo));
            case TipoDeComportamiento.SatRechazo422:
                return Registrar(entrada, Error(HttpStatusCode.UnprocessableEntity, "sat_rejected", detalle: comportamiento.Codigo + ": " + comportamiento.Detalle));
            case TipoDeComportamiento.Interno500 or TipoDeComportamiento.NoDisponible503 or TipoDeComportamiento.Corte:
                if (comportamiento.ConTimbre)
                {
                    var f = Timbrar(Crear(json!, llave));
                    entrada.IdDocumento = f.Id;
                    entrada.EnProceso = false;
                }
                else
                {
                    Olvidar(entrada, llave);
                }
                return comportamiento.Tipo switch
                {
                    TipoDeComportamiento.Interno500 => Error(HttpStatusCode.InternalServerError, "internal_error"),
                    TipoDeComportamiento.NoDisponible503 => Error(HttpStatusCode.ServiceUnavailable, "pac_unavailable"),
                    _ => throw new HttpRequestException("Conexión cortada por el falso."),
                };
            case TipoDeComportamiento.EnProceso202 or TipoDeComportamiento.Reconciliacion202:
                var enEspera = Crear(json!, llave);
                enEspera.NecesitaReconciliacion = comportamiento.Tipo == TipoDeComportamiento.Reconciliacion202;
                entrada.IdDocumento = enEspera.Id;
                return Registrar(entrada, Json(HttpStatusCode.Accepted, Recurso(enEspera)));
            default:
                var timbrada = Timbrar(Crear(json!, llave));
                entrada.IdDocumento = timbrada.Id;
                return Registrar(entrada, Json(HttpStatusCode.Created, Recurso(timbrada)));
        }
    }

    /// <summary>Marca la clave como resuelta y guarda la respuesta original para repetirla (R1). Las 4xx de negocio y las 2xx se guardan.</summary>
    private static HttpResponseMessage Registrar(Entrada entrada, HttpResponseMessage r)
    {
        entrada.EnProceso = false;
        entrada.Respuesta = (r.StatusCode, r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
        return r;
    }

    private void Olvidar(Entrada entrada, string llave) => _claves.Remove((llave, entrada.Clave));

    private HttpResponseMessage? Validar(string cuerpo, out JsonObject? json)
    {
        json = null;
        try
        {
            json = JsonNode.Parse(cuerpo) as JsonObject;
        }
        catch (JsonException)
        {
            json = null;
        }
        if (json is null) { return Error(HttpStatusCode.BadRequest, "validation_error"); }

        if (json["items"] is not JsonArray items || items.Count < 1 || items.Count > _o.MaximoDeConceptos)
        {
            return Error(HttpStatusCode.BadRequest, "validation_error");
        }
        foreach (var c in items)
        {
            if (c is not JsonObject concepto || !EsMayorQueCero(concepto["quantity"]) || !EsMayorQueCero(concepto["unitPrice"]))
            {
                return Error(HttpStatusCode.BadRequest, "validation_error");
            }
        }
        if (json["lineDecimals"] is JsonNode d && d.GetValue<int>() is not (2 or 6))
        {
            return Error(HttpStatusCode.BadRequest, "validation_error");
        }
        if (json["fecha"] is JsonNode f && DateTimeOffset.TryParse(f.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var fecha)
            && reloj.Ahora - fecha > TimeSpan.FromHours(_o.HorasMaximasHaciaAtras))
        {
            return Error(HttpStatusCode.BadRequest, "validation_error", "fecha_out_of_range");
        }
        return null;
    }

    private static bool EsMayorQueCero(JsonNode? n) =>
        n is JsonValue v && v.TryGetValue<decimal>(out var x) && x > 0;

    private HttpResponseMessage VistaPrevia(string cuerpo)
    {
        var invalido = Validar(cuerpo, out var json);
        return invalido ?? Json(HttpStatusCode.OK, new JsonObject { ["valid"] = true, ["total"] = _o.CalcularTotal(json!) });
    }

    private FacturaDelFalso Crear(JsonObject json, string llave)
    {
        var n = _facturas.Count + 1;
        var f = new FacturaDelFalso
        {
            Id = $"inv_{n:D6}",
            Serie = json["serie"]?.GetValue<string>() ?? string.Empty,
            Folio = json["folio"]?.ToString() ?? string.Empty,
            RfcReceptor = json["receiver"]?["rfc"]?.GetValue<string>() ?? string.Empty,
            Total = _o.CalcularTotal(json),
            EnModoReal = llave.StartsWith(PrefijoReal, StringComparison.Ordinal),
            CreadaEn = reloj.Ahora,
        };
        _facturas.Add(f);
        return f;
    }

    private FacturaDelFalso Timbrar(FacturaDelFalso f)
    {
        var bytes = new byte[16];
        BitConverter.GetBytes(Timbres + 1).CopyTo(bytes, 0);
        f.Uuid = new Guid(bytes).ToString().ToUpperInvariant();
        f.Estado = "stamped";
        f.Certificador = Certificador;
        f.Xml = string.Create(CultureInfo.InvariantCulture,
            $"<cfdi:Comprobante xmlns:cfdi=\"http://www.sat.gob.mx/cfd/4\" Serie=\"{f.Serie}\" Folio=\"{f.Folio}\" Total=\"{f.Total:0.00}\">"
            + $"<cfdi:Receptor Rfc=\"{f.RfcReceptor}\"/><cfdi:Complemento><tfd:TimbreFiscalDigital xmlns:tfd=\"http://www.sat.gob.mx/TimbreFiscalDigital\" UUID=\"{f.Uuid}\" RfcProvCertif=\"{f.Certificador}\"/></cfdi:Complemento></cfdi:Comprobante>");
        Timbres++;
        return f;
    }

    // ---------- cancelación (R6) ----------

    private HttpResponseMessage Cancelar(Entrada entrada, string ruta, string cuerpo, string llave)
    {
        entrada.EsCancelacion = true;
        var id = ruta["/v1/invoices/".Length..^"/cancel".Length];
        var f = Buscar(id);
        JsonObject? json = null;
        try { json = JsonNode.Parse(cuerpo) as JsonObject; }
        catch (JsonException) { json = null; }
        var motivo = json?["motivo"]?.GetValue<string>();
        if (f is null)
        {
            Olvidar(entrada, llave);
            return Error(HttpStatusCode.NotFound, "not_found");
        }
        if (motivo is not ("01" or "02" or "03" or "04") || f.Estado != "stamped")
        {
            return Registrar(entrada, Error(HttpStatusCode.BadRequest, "validation_error"));
        }

        var c = _guionDeCancelaciones.Count > 0 ? _guionDeCancelaciones.Dequeue()
            : _guionDeEnvios.Count > 0 && _guionDeEnvios.Peek().Tipo is TipoDeComportamiento.Limite429 or TipoDeComportamiento.Interno500
                or TipoDeComportamiento.NoDisponible503 or TipoDeComportamiento.Corte or TipoDeComportamiento.SinSaldo402 ? _guionDeEnvios.Dequeue() : null;
        switch (c?.Tipo)
        {
            case TipoDeComportamiento.Limite429:
                Olvidar(entrada, llave);
                return Limite429(c.RetryAfterSegundos);
            case TipoDeComportamiento.SinSaldo402:
                Olvidar(entrada, llave);
                return Error(HttpStatusCode.PaymentRequired, "insufficient_credits");
            case TipoDeComportamiento.CancelacionRechazada:
                if (_o.CancelacionRechazadaConsumeTimbre) { CancelacionesCobradas++; }
                var rechazo = Error(HttpStatusCode.UnprocessableEntity, "sat_rejected");
                var nodo = JsonNode.Parse(rechazo.Content.ReadAsStringAsync().GetAwaiter().GetResult())!;
                nodo["satStatus"] = c.Codigo;
                if (c.Detalle is not null) { nodo["satMessage"] = c.Detalle; }
                return Registrar(entrada, Json(HttpStatusCode.UnprocessableEntity, nodo));
            case TipoDeComportamiento.Interno500 or TipoDeComportamiento.NoDisponible503 or TipoDeComportamiento.Corte:
                if (c.ConTimbre)
                {
                    Aceptar(f, motivo);
                    entrada.IdDocumento = f.Id;
                    entrada.EnProceso = false;
                }
                else
                {
                    Olvidar(entrada, llave);
                }
                return c.Tipo switch
                {
                    TipoDeComportamiento.Interno500 => Error(HttpStatusCode.InternalServerError, "internal_error"),
                    TipoDeComportamiento.NoDisponible503 => Error(HttpStatusCode.ServiceUnavailable, "pac_unavailable"),
                    _ => throw new HttpRequestException("Conexión cortada por el falso."),
                };
            default:
                Aceptar(f, motivo);
                if (c?.Tipo == TipoDeComportamiento.CancelacionPendiente)
                {
                    f.Estado = "cancel_pending";
                    f.TieneAcuse = false;
                }
                entrada.IdDocumento = f.Id;
                return Registrar(entrada, Json(HttpStatusCode.Accepted, Recurso(f)));
        }
    }

    private void Aceptar(FacturaDelFalso f, string motivo)
    {
        f.Estado = "cancelled";
        f.TieneAcuse = true;
        f.MotivoDeCancelacion = motivo;
        CancelacionesCobradas++;
    }

    // ---------- consulta (R4) ----------

    private HttpResponseMessage Listar(System.Collections.Specialized.NameValueCollection q, string llave)
    {
        var limite = 10;
        if (q["limit"] is { } l && (!int.TryParse(l, CultureInfo.InvariantCulture, out limite) || limite < 1)) { return Error(HttpStatusCode.BadRequest, "validation_error"); }
        limite = Math.Min(limite, 100);
        var pagina = 1;
        if (q["page"] is { } p && (!int.TryParse(p, CultureInfo.InvariantCulture, out pagina) || pagina < 1)) { return Error(HttpStatusCode.BadRequest, "validation_error"); }
        if (_paginasConFalla.Contains(pagina)) { return Error(HttpStatusCode.ServiceUnavailable, "pac_unavailable"); }

        var modoReal = llave.StartsWith(PrefijoReal, StringComparison.Ordinal);
        var filtradas = _facturas.Where(f => f.EnModoReal == modoReal)
            .Where(f => q["serie"] is not { } s || f.Serie == s)
            .Where(f => q["status"] is not { } st || f.Estado == st)
            .Where(f => q["uuid"] is not { } u || string.Equals(f.Uuid, u, StringComparison.OrdinalIgnoreCase))
            .Where(f => q["q"] is not { } t
                || f.Folio.Contains(t, StringComparison.OrdinalIgnoreCase) || f.RfcReceptor.Contains(t, StringComparison.OrdinalIgnoreCase)
                || (f.Uuid?.Contains(t, StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderByDescending(f => f.CreadaEn).ThenByDescending(f => f.Id, StringComparer.Ordinal)
            .ToList();
        var datos = new JsonArray();
        foreach (var f in filtradas.Skip((pagina - 1) * limite).Take(limite)) { datos.Add(Recurso(f)); }

        // Sobre observado en el sandbox el 2026-12-12: {object, data, has_more}. El parámetro page y el orden son pendiente de dato.
        return Json(HttpStatusCode.OK, new JsonObject { ["object"] = "list", ["data"] = datos, ["has_more"] = filtradas.Count > pagina * limite });
    }

    private FacturaDelFalso? Buscar(string id) => _facturas.Find(f => f.Id == id);

    // ---------- descargas (R10) ----------

    private HttpResponseMessage Descargar(string token)
    {
        if (!_ligas.TryGetValue(token, out var liga)) { return Error(HttpStatusCode.NotFound, "not_found"); }
        if (reloj.Ahora >= liga.Vence)
        {
            // El código de una liga vencida es pendiente de dato: 403 es del falso.
            return Error(HttpStatusCode.Forbidden, "link_expired");
        }
        var f = Buscar(liga.IdDocumento)!;
        return Texto(HttpStatusCode.OK, liga.EsAcuse ? $"<Acuse Id=\"{f.Id}\" Motivo=\"{f.MotivoDeCancelacion}\"/>" : f.Xml!, "application/xml");
    }

    private string NuevaLiga(FacturaDelFalso f, bool acuse)
    {
        var token = Guid.NewGuid().ToString("N");
        _ligas[token] = new Liga(f.Id, acuse, reloj.Ahora + _o.VigenciaDeLiga);
        return "https://falso.invalid/files/" + token;
    }

    // ---------- forma de las respuestas ----------

    private JsonObject Recurso(FacturaDelFalso f)
    {
        var r = new JsonObject
        {
            ["id"] = f.Id,
            ["status"] = f.Estado,
            ["livemode"] = f.EnModoReal,
            ["serie"] = f.Serie,
            // Como el recurso real (IT-590): «folio» es la secuencia numérica interna de la cuenta y el folio enviado viene en «folioText».
            ["folio"] = int.Parse(f.Id[4..], System.Globalization.CultureInfo.InvariantCulture),
            ["folioText"] = f.Folio,
            ["total"] = f.Total,
            ["receiver"] = new JsonObject { ["rfc"] = f.RfcReceptor },
            ["needsReconciliation"] = f.NecesitaReconciliacion,
        };
        if (f.Uuid is not null) { r["uuid"] = f.Uuid; }
        r["files"] = f.Xml is null ? new JsonObject { ["status"] = "pending" } : new JsonObject { ["status"] = "ready", ["xmlUrl"] = NuevaLiga(f, acuse: false) };
        if (f.Estado == "stamp_failed") { r["failure"] = new JsonObject { ["code"] = f.CodigoDeFalla, ["detail"] = f.DetalleDeFalla }; }
        if (f.TieneAcuse) { r["cancellation"] = new JsonObject { ["acuseUrl"] = NuevaLiga(f, acuse: true) }; }
        return r;
    }

    // Sobre real (visto en el sandbox, IT-592): application/problem+json con type, title, status, code, detail (puede venir vacío) y errors [{path, message}] en la validación.
    private static HttpResponseMessage Error(HttpStatusCode estado, string codigo, string? subcodigo = null, string? detalle = null)
    {
        var e = new JsonObject { ["type"] = "https://falso.invalid/errors/" + codigo, ["title"] = codigo, ["status"] = (int)estado, ["code"] = codigo, ["detail"] = detalle ?? string.Empty };
        if (subcodigo is not null) { e["subcode"] = subcodigo; }
        return Texto(estado, e.ToJsonString(), "application/problem+json");
    }

    private static HttpResponseMessage Limite429(int segundos)
    {
        var r = Error((HttpStatusCode)429, "rate_limited");
        r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(segundos));
        return r;
    }

    private static HttpResponseMessage Json(HttpStatusCode estado, JsonNode cuerpo) => Texto(estado, cuerpo.ToJsonString(), "application/json");

    private static HttpResponseMessage Texto(HttpStatusCode estado, string cuerpo, string tipo = "application/json") =>
        new(estado) { Content = new StringContent(cuerpo, Encoding.UTF8, tipo) };

    private sealed class Entrada(string clave, string identidad, DateTimeOffset creadaEn)
    {
        public string Clave { get; } = clave;

        public string Identidad { get; } = identidad;

        public DateTimeOffset CreadaEn { get; } = creadaEn;

        public bool EnProceso { get; set; }

        public bool EsCancelacion { get; set; }

        public string? IdDocumento { get; set; }

        public (HttpStatusCode Estado, string Cuerpo)? Respuesta { get; set; }
    }

    private sealed record Liga(string IdDocumento, bool EsAcuse, DateTimeOffset Vence);

    /// <summary>Punto de espera de una alta: la prueba sabe cuándo entró y decide cuándo sigue (sin dormir).</summary>
    public sealed class Compuerta
    {
        internal TaskCompletionSource Entro { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource Liberada { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task EntroAsync => Entro.Task;

        public void Liberar() => Liberada.TrySetResult();
    }
}
