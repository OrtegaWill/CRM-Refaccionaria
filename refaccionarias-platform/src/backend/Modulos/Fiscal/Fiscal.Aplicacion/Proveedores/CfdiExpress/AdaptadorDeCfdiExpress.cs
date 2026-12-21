using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using Microsoft.Extensions.Logging;
using Plataforma.Compartido;
using Plataforma.Fiscal.Aplicacion.Cola;

namespace Plataforma.Fiscal.Aplicacion.Proveedores.CfdiExpress;

/// <summary>
/// Adaptador del puerto de timbrado contra CFDI Express (SPEC-FIS-002; IT-416, FX3). Sella el proveedor; la solicitud son los bytes guardados que manda la cola. Aplica la consulta antes de
/// reenviar (§6.2.1) con el reloj inyectado: con id solo consulta, sin id y con la clave vigente reenvía igual, con la clave vencida busca por serie y folio en todas las páginas. La llave
/// viaja solo como <c>Authorization: Bearer</c> a la dirección base configurada; nunca a una liga de descarga, a un registro ni a un mensaje. El registro técnico solo lleva método, ruta,
/// código, duración y SHA-256 (§6.3).
/// </summary>
public sealed partial class AdaptadorDeCfdiExpress(
    HttpMessageHandler manejador, OpcionesDeCfdiExpress opciones, IReloj reloj, IComprobanteGuardado guardados, ILogger<AdaptadorDeCfdiExpress> registro, IFuenteDeLlave? fuente = null)
    : IProveedorTimbrado, IDisposable
{
    /// <summary>Clave del proveedor en <c>fis_comprobante.proveedor</c>.</summary>
    public const string ClaveDelProveedor = "cfdiexpress";

    /// <summary>Máximo por página del listado (R4).</summary>
    public const int PorPagina = 100;

    /// <summary>Tope de páginas de una búsqueda: más allá, la búsqueda cuenta como incompleta (nunca como «ninguna»).</summary>
    public const int MaximoDePaginas = 200;

    /// <summary>Largo de <c>fis_comprobante.proveedor_documento_id</c> (<c>fis/0007</c>; largo real del proveedor: pendiente de dato).</summary>
    public const int LargoDelId = 64;

    private readonly HttpClient _http = new(manejador, disposeHandler: false) { BaseAddress = opciones.UrlBase, Timeout = Timeout.InfiniteTimeSpan };
    private readonly LectorDeLlave _llave = new(opciones.ArchivoDeLlave, opciones.Ambiente);
    private readonly ILogger<AdaptadorDeCfdiExpress> _registro = registro;

    public string Clave => ClaveDelProveedor;

    public void Dispose() => _http.Dispose();

    public bool EsDeDesarrollo => false;

    /// <summary>§5.1: sella el proveedor; sin búsqueda por referencia (R4); rechazo no definitivo (D-07); sin descuento por concepto (R5). Cuerpo máximo: sin valor publicado.</summary>
    public CapacidadesDeProveedor Capacidades { get; } =
        new(SellaElEmisor: false, ConsultaPorReferencia: false, TamanoMaximoXml: int.MaxValue, ConsultaReceptor: false, RechazoDefinitivo: false, DescuentoPorConcepto: false);

    public async Task<ResultadoDeTimbrado> TimbrarAsync(SolicitudDeTimbrado s, CancellationToken c)
    {
        ArgumentNullException.ThrowIfNull(s);
        var (llave, problema) = await PrepararAsync(s.Ambiente, s.Referencia, null, c);
        if (llave is null)
        {
            return new ResultadoDeTimbrado.CuentaDetenida(problema!);
        }

        var esperado = await guardados.LeerAsync(s.Referencia, c);
        var paso = ConsultaAntesDeReenviar.Decidir(s.ProveedorDocumentoId, s.ClavePrimerEnvioEn, reloj.Ahora, opciones.Vigencia, opciones.Margen);
        var resultado = paso switch
        {
            PasoAntesDeEnviar.Consultar => await ConsultarPorIdAsync(llave, s.ProveedorDocumentoId!, esperado, c),
            PasoAntesDeEnviar.Buscar => await BuscarYConsultarAsync(llave, esperado, c),
            _ => await AltaAsync(llave, s, esperado, c),
        };
        if (resultado.ProveedorDocumentoId is { Length: > LargoDelId } largo)
        {
            // El id no cabe y la cola no lo guarda (FX2): queda el rastro con su largo, nunca el id ni el cuerpo.
            IdDemasiadoLargo(largo.Length, LargoDelId);
        }

        return resultado;
    }

    /// <summary>Sin búsqueda por referencia (R4): la recuperación sigue §6.2.1 dentro de <see cref="TimbrarAsync"/>.</summary>
    public Task<ResultadoDeBusqueda> BuscarAsync(ReferenciaDeEnvio r, CancellationToken c) => Task.FromResult<ResultadoDeBusqueda>(new ResultadoDeBusqueda.NoAdmitido());

    public async Task<ResultadoDeCancelacion> CancelarAsync(SolicitudDeCancelacion s, CancellationToken c)
    {
        ArgumentNullException.ThrowIfNull(s);
        var (llave, problema) = await PrepararAsync(s.Ambiente, s.Referencia, s.EmisorRfc, c);
        if (llave is null)
        {
            return new ResultadoDeCancelacion.CuentaDetenida(problema!);
        }

        var (lectura, recurso, plazo) = await PorFolioFiscalAsync(llave, s.Uuid, c);
        switch (lectura)
        {
            case Lectura.NoAbrio:
                return new ResultadoDeCancelacion.NoEnviado("No se pudo conectar con el proveedor.");
            case Lectura.Respuesta when recurso is null:
                return new ResultadoDeCancelacion.NoSeSabe("El proveedor no tiene un documento con ese folio fiscal.");
            case not Lectura.Respuesta:
                return Cancelacion(lectura, plazo);
        }

        var cuerpo = new Dictionary<string, string> { ["motivo"] = s.Motivo };
        if (s.SustitutoUuid is { } sustituto)
        {
            cuerpo["folioSustitucion"] = sustituto;
        }

        var bytes = JsonSerializer.SerializeToUtf8Bytes(cuerpo);
        var (transporte, r) = await EnviarAsync(llave, HttpMethod.Post, "v1/invoices/" + Uri.EscapeDataString(recurso!.Id) + "/cancel", bytes, ClaveDeCancelacion(s.Referencia, s.NumeroDeSolicitud), c);
        if (r is null)
        {
            return transporte == Transporte.NoAbrio
                ? new ResultadoDeCancelacion.NoEnviado("No se pudo conectar con el proveedor.")
                : new ResultadoDeCancelacion.NoSeSabe("Se cortó la comunicación con el proveedor después de enviar.");
        }

        // Cancelación repetida (IT-590): tras cancelar, la misma clave responde 400 sin mensaje en lugar de repetir la respuesta. Se consulta el estado: si ya consta cancelado, es la misma
        // cancelación y se baja el acuse; si no, sigue la clasificación normal.
        if (r.Codigo == 400 && await PorFolioFiscalAsync(llave, s.Uuid, c) is (Lectura.Respuesta, { Estado: "cancelled" } previo, _))
        {
            return await DescargarAsync(llave, previo, acuse: true, c) is ResultadoDeDescarga.Archivo acusePrevio
                ? new ResultadoDeCancelacion.Cancelado(acusePrevio.Bytes)
                : new ResultadoDeCancelacion.NoSeSabe("El proveedor ya había cancelado pero el acuse no se pudo descargar todavía.");
        }

        if (ClasificadorDeRespuestas.Cancelacion(r) is { } final)
        {
            return final;
        }

        var cancelado = RecursoDelProveedor.Leer(r.Cuerpo)!;
        return await DescargarAsync(llave, cancelado, acuse: true, c) is ResultadoDeDescarga.Archivo archivo
            ? new ResultadoDeCancelacion.Cancelado(archivo.Bytes)
            : new ResultadoDeCancelacion.NoSeSabe("El proveedor canceló pero el acuse no se pudo descargar todavía.");
    }

    public async Task<ResultadoDeEstado> ConsultarEstadoAsync(DatosDeConsulta d, CancellationToken c)
    {
        ArgumentNullException.ThrowIfNull(d);
        var (llave, problema) = await PrepararAsync(d.Ambiente, null, d.EmisorRfc, c);
        if (llave is null)
        {
            return new ResultadoDeEstado.NoSeSabe(problema!);
        }

        var (lectura, recurso, _) = await PorFolioFiscalAsync(llave, d.Uuid, c);
        if (lectura != Lectura.Respuesta)
        {
            return new ResultadoDeEstado.NoSeSabe("No se pudo consultar al proveedor.");
        }

        return recurso?.Estado switch
        {
            null => new ResultadoDeEstado.NoEncontrado(),
            "stamped" => new ResultadoDeEstado.Vigente(),
            "cancel_pending" => new ResultadoDeEstado.CancelacionEnProceso(),

            // El campo con la fecha de cancelación es pendiente de dato (§6.7): sin él, la hora en que se observó.
            "cancelled" => new ResultadoDeEstado.Cancelado(recurso.CanceladoEn ?? reloj.Ahora),
            _ => new ResultadoDeEstado.NoSeSabe("Estado del proveedor no reconocido."),
        };
    }

    public async Task<ResultadoDeDescarga> DescargarAsync(string uuid, TipoDeArchivo tipo, CancellationToken c)
    {
        var (llave, problema) = await PrepararAsync(AmbientesFiscales.Pruebas, null, null, c);
        if (llave is null)
        {
            return new ResultadoDeDescarga.NoSeSabe(problema!);
        }

        var (lectura, recurso, _) = await PorFolioFiscalAsync(llave, uuid, c);
        if (lectura != Lectura.Respuesta)
        {
            return new ResultadoDeDescarga.NoSeSabe("No se pudo consultar al proveedor.");
        }

        return recurso is null ? new ResultadoDeDescarga.NoExiste() : await DescargarAsync(llave, recurso, tipo == TipoDeArchivo.Acuse, c);
    }

    /// <summary>Lectura sin efecto (§5.2): autenticación y modo. 401, 402 o 403: cuenta detenida; otra falla: no se sabe.</summary>
    public async Task<ResultadoDePrueba> ProbarAsync(CancellationToken c)
    {
        var (llave, problema) = await PrepararAsync(AmbientesFiscales.Pruebas, null, null, c);
        if (llave is null)
        {
            return new ResultadoDePrueba.CuentaDetenida(problema!);
        }

        var (_, r) = await EnviarAsync(llave, HttpMethod.Get, "v1/invoices?limit=1", null, null, c);
        return r?.Codigo switch
        {
            200 when Listado(r.Cuerpo) is { } l && l.Recursos.All(x => x.Livemode is false) => new ResultadoDePrueba.Correcta(),
            401 or 402 or 403 => new ResultadoDePrueba.CuentaDetenida($"El proveedor rechazó la cuenta ({r.Codigo})."),
            _ => new ResultadoDePrueba.NoSeSabe("El proveedor no respondió como se esperaba."),
        };
    }

    /// <summary>
    /// Clave de idempotencia de la cancelación: <c>{referencia}-c{n}</c> (§6.7). Con la misma clave el proveedor no cobra otra cancelación (R6); una clave nueva cuesta un timbre, así que la cola
    /// solo sube <c>n</c> tras una respuesta definitiva.
    /// </summary>
    public static string ClaveDeCancelacion(ReferenciaDeEnvio referencia, int numero)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        ArgumentOutOfRangeException.ThrowIfLessThan(numero, 1);
        return string.Create(CultureInfo.InvariantCulture, $"{referencia.Valor}-c{numero}");
    }

    // ---------- timbrar ----------

    private async Task<ResultadoDeTimbrado> AltaAsync(string llave, SolicitudDeTimbrado s, ComprobanteBuscado? esperado, CancellationToken c)
    {
        // La nota de crédito tiene su ruta (IT-590, FX8); se consulta y cancela como cualquier comprobante por v1/invoices/{id}.
        var ruta = ConvertidorDeSolicitud.EsNotaDeCredito(s.Xml.Span) ? "v1/credit_notes" : "v1/invoices";
        var (transporte, r) = await EnviarAsync(llave, HttpMethod.Post, ruta, s.Xml.ToArray(), s.ClaveDeIdempotencia, c);
        if (r is null)
        {
            return transporte == Transporte.NoAbrio
                ? new ResultadoDeTimbrado.NoEnviado("No se pudo conectar con el proveedor.")
                : new ResultadoDeTimbrado.NoSeSabe("Se cortó la comunicación con el proveedor después de enviar.");
        }

        return await ResolverAsync(llave, ClasificadorDeRespuestas.Clasificar(r, esAlta: true, esperado), esperado, c);
    }

    private async Task<ResultadoDeTimbrado> ConsultarPorIdAsync(string llave, string id, ComprobanteBuscado? esperado, CancellationToken c)
    {
        var (_, r) = await EnviarAsync(llave, HttpMethod.Get, "v1/invoices/" + Uri.EscapeDataString(id), null, null, c);
        if (r is null)
        {
            // Una consulta que no se pudo hacer no dice nada del envío: nunca NoEnviado.
            return new ResultadoDeTimbrado.NoSeSabe("No se pudo consultar al proveedor.") { ProveedorDocumentoId = id };
        }

        var resultado = await ResolverAsync(llave, ClasificadorDeRespuestas.Clasificar(r, esAlta: false, esperado), esperado, c);
        return resultado.ProveedorDocumentoId is null ? resultado with { ProveedorDocumentoId = id } : resultado;
    }

    /// <summary>§6.2.1 paso 4: sin <c>POST</c>; todas las páginas; una incompleta nunca es «ninguna».</summary>
    private async Task<ResultadoDeTimbrado> BuscarYConsultarAsync(string llave, ComprobanteBuscado? esperado, CancellationToken c)
    {
        if (esperado is null)
        {
            return new ResultadoDeTimbrado.NoSeSabe("No se encontró el comprobante guardado para buscarlo en el proveedor.", RequiereAtencion: true);
        }

        var renglones = new List<RenglonDeBusqueda>();
        var completa = false;
        for (var pagina = 1; pagina <= MaximoDePaginas; pagina++)
        {
            var ruta = string.Create(
                CultureInfo.InvariantCulture,
                $"v1/invoices?serie={Uri.EscapeDataString(esperado.Serie)}&q={Uri.EscapeDataString(esperado.Folio)}&limit={PorPagina}&page={pagina}");
            var (_, r) = await EnviarAsync(llave, HttpMethod.Get, ruta, null, null, c);
            switch (r?.Codigo)
            {
                case 401 or 402 or 403:
                    return new ResultadoDeTimbrado.CuentaDetenida($"El proveedor rechazó la cuenta ({r.Codigo}).");
                case 429:
                    return new ResultadoDeTimbrado.NoDisponible("El proveedor limitó las peticiones (429).", r.ReintentarDespues);
            }

            if (r?.Codigo != 200 || Listado(r.Cuerpo) is not { } listado)
            {
                break;
            }

            renglones.AddRange(listado.Recursos
                .Where(x => x.Livemode is false && x.Serie is not null && x.Folio is not null && x.ReceptorRfc is not null && x.Total is not null)
                .Select(x => new RenglonDeBusqueda(x.Id, x.Serie!, x.Folio!, x.ReceptorRfc!, x.Total!.Value)));

            // Sobre observado: {object, data, has_more}. Sin has_more, sigue mientras la página venga llena.
            if (!(listado.HayMas ?? listado.Recursos.Count >= PorPagina))
            {
                completa = true;
                break;
            }
        }

        return ConsultaAntesDeReenviar.Clasificar(renglones, completa, esperado) switch
        {
            DesenlaceDeBusqueda.Una una => await ConsultarPorIdAsync(llave, una.ProveedorDocumentoId, esperado, c),
            DesenlaceDeBusqueda.Ninguna => new ResultadoDeTimbrado.NoSeSabe(ConsultaAntesDeReenviar.MotivoClaveVencida, RequiereAtencion: true),
            DesenlaceDeBusqueda.Varias => new ResultadoDeTimbrado.NoSeSabe(ConsultaAntesDeReenviar.MotivoPosibleDuplicado, RequiereAtencion: true),
            _ => new ResultadoDeTimbrado.NoSeSabe("La búsqueda en el proveedor quedó incompleta; se repetirá completa."),
        };
    }

    /// <summary>Un recurso timbrado se acepta solo con su XML descargado y comprobado; mientras no, <c>NoSeSabe</c> con el id.</summary>
    private async Task<ResultadoDeTimbrado> ResolverAsync(string llave, Clasificacion clasificacion, ComprobanteBuscado? esperado, CancellationToken c)
    {
        if (clasificacion is Clasificacion.Final final)
        {
            return final.Resultado;
        }

        var (recurso, repetida) = (Clasificacion.Descargar)clasificacion;
        var descarga = await DescargarAsync(llave, recurso, acuse: false, c);
        ResultadoDeTimbrado resultado = descarga switch
        {
            ResultadoDeDescarga.Archivo a when VerificarXml(a.Bytes.Span, esperado) is { } uuid => repetida
                ? new ResultadoDeTimbrado.YaTimbrado(uuid, a.Bytes)
                : new ResultadoDeTimbrado.Timbrado(a.Bytes),
            ResultadoDeDescarga.Archivo => new ResultadoDeTimbrado.NoSeSabe("El XML timbrado no coincide con el comprobante guardado.", RequiereAtencion: true),
            ResultadoDeDescarga.NoExiste => new ResultadoDeTimbrado.NoSeSabe("El proveedor no entregó el XML timbrado.", RequiereAtencion: true),
            _ => new ResultadoDeTimbrado.NoSeSabe("El XML timbrado aún no se pudo descargar."),
        };
        return resultado with { ProveedorDocumentoId = recurso.Id };
    }

    /// <summary>
    /// Parte de §6.4 que cabe sin el convertidor (FX4): XML sin DTD, un solo timbre con folio fiscal válido, serie, folio y RFC del receptor iguales a lo guardado y total dentro de la tolerancia (DEC-245). El certificador no se
    /// fija (R3, CP-FIS-125). Sello y <c>NoCertificado</c>: pendiente (verificación completa).
    /// </summary>
    public static string? VerificarXml(ReadOnlySpan<byte> xml, ComprobanteBuscado? esperado)
    {
        var doc = new XmlDocument { XmlResolver = null };
        try
        {
            using var flujo = new MemoryStream(xml.ToArray());
            using var lector = XmlReader.Create(flujo, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            doc.Load(lector);
        }
        catch (XmlException)
        {
            return null;
        }

        var raiz = doc.DocumentElement;
        var timbres = doc.GetElementsByTagName("TimbreFiscalDigital", "http://www.sat.gob.mx/TimbreFiscalDigital");
        if (raiz is null || timbres.Count != 1 || timbres[0] is not XmlElement timbre || !Guid.TryParseExact(timbre.GetAttribute("UUID"), "D", out _))
        {
            return null;
        }

        if (esperado is not null)
        {
            var receptor = raiz.GetElementsByTagName("Receptor", raiz.NamespaceURI);
            if (raiz.GetAttribute("Serie") != esperado.Serie
                || raiz.GetAttribute("Folio") != esperado.Folio
                || receptor.Count != 1 || ((XmlElement)receptor[0]!).GetAttribute("Rfc") != esperado.ReceptorRfc
                || !decimal.TryParse(raiz.GetAttribute("Total"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var total) || !esperado.TotalCoincide(total))
            {
                return null;
            }
        }

        return timbre.GetAttribute("UUID");
    }

    // ---------- descargas (R10: ligas de 15 minutos) ----------

    private async Task<ResultadoDeDescarga> DescargarAsync(string llave, RecursoDelProveedor recurso, bool acuse, CancellationToken c)
    {
        for (var vuelta = 0; vuelta < 2; vuelta++)
        {
            var url = acuse ? recurso.AcuseUrl : recurso.XmlUrl;
            if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out var liga) || liga.Scheme != Uri.UriSchemeHttps)
            {
                return new ResultadoDeDescarga.NoDisponibleAun();
            }

            // La liga firmada va sin Bearer: la llave solo viaja a la dirección base.
            using var peticion = new HttpRequestMessage(HttpMethod.Get, liga);
            var (_, r) = await MandarAsync(peticion, c);
            if (r is null)
            {
                return new ResultadoDeDescarga.NoSeSabe("Se cortó la descarga.");
            }

            if (r.Codigo == 200 && r.Cuerpo is { Length: > 0 } contenido)
            {
                return new ResultadoDeDescarga.Archivo(Encoding.UTF8.GetBytes(contenido));
            }

            // Liga vencida (el código exacto es pendiente de dato) u otra falla: se consulta el recurso para una liga nueva, una vez (CE-9, CP-FIS-131).
            var (_, nuevo) = await EnviarAsync(llave, HttpMethod.Get, "v1/invoices/" + Uri.EscapeDataString(recurso.Id), null, null, c);
            if (nuevo?.Codigo != 200 || RecursoDelProveedor.Leer(nuevo.Cuerpo) is not { } fresco)
            {
                return new ResultadoDeDescarga.NoSeSabe("No se pudo renovar la liga de descarga.");
            }

            recurso = fresco;
        }

        return new ResultadoDeDescarga.NoExiste();
    }

    // ---------- consulta por folio fiscal ----------

    private enum Lectura
    {
        Respuesta,
        NoAbrio,
        Incierta,
        CuentaDetenida,
        Limite,
    }

    // Sobre del listado observado en el sandbox (2026-12-12): {object, data, has_more}. Pendiente de dato del proveedor: paginación por page o cursor y orden.
    private async Task<(Lectura Lectura, RecursoDelProveedor? Recurso, TimeSpan? Plazo)> PorFolioFiscalAsync(string llave, string uuid, CancellationToken c)
    {
        var (transporte, r) = await EnviarAsync(llave, HttpMethod.Get, "v1/invoices?uuid=" + Uri.EscapeDataString(uuid) + "&limit=" + PorPagina.ToString(CultureInfo.InvariantCulture), null, null, c);
        switch (r?.Codigo)
        {
            case null:
                return (transporte == Transporte.NoAbrio ? Lectura.NoAbrio : Lectura.Incierta, null, null);
            case 401 or 402 or 403:
                return (Lectura.CuentaDetenida, null, null);
            case 429:
                return (Lectura.Limite, null, r.ReintentarDespues);
            case 200 when Listado(r.Cuerpo) is { } l:
                var propios = l.Recursos.Where(x => x.Livemode is false && string.Equals(x.Uuid, uuid, StringComparison.OrdinalIgnoreCase)).ToList();
                return propios.Count switch
                {

                    // Con has_more: true, la ausencia en esta página no prueba que no exista (DEC-296 punto 4): no se afirma.
                    0 => l.HayMas is true ? (Lectura.Incierta, null, null) : (Lectura.Respuesta, null, null),
                    1 => (Lectura.Respuesta, propios[0], null),
                    _ => (Lectura.Incierta, null, null),
                };
            default:
                return (Lectura.Incierta, null, null);
        }
    }

    private static ResultadoDeCancelacion Cancelacion(Lectura lectura, TimeSpan? plazo) => lectura switch
    {
        Lectura.CuentaDetenida => new ResultadoDeCancelacion.CuentaDetenida("El proveedor rechazó la cuenta."),
        Lectura.Limite => new ResultadoDeCancelacion.NoDisponible("El proveedor limitó las peticiones (429).", plazo),
        _ => new ResultadoDeCancelacion.NoSeSabe("No se pudo consultar al proveedor."),
    };

    private sealed record ListadoDelProveedor(IReadOnlyList<RecursoDelProveedor> Recursos, bool? HayMas);

    private static ListadoDelProveedor? Listado(string? cuerpo)
    {
        if (string.IsNullOrWhiteSpace(cuerpo))
        {
            return null;
        }

        try
        {
            var raiz = JsonElement.Parse(cuerpo);
            if (raiz.ValueKind != JsonValueKind.Object || !raiz.TryGetProperty("data", out var datos) || datos.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var recursos = new List<RecursoDelProveedor>();
            foreach (var e in datos.EnumerateArray())
            {
                if (RecursoDelProveedor.Leer(e) is not { } recurso)
                {
                    return null;
                }

                recursos.Add(recurso);
            }

            bool? hayMas = raiz.TryGetProperty("has_more", out var h) && h.ValueKind is JsonValueKind.True or JsonValueKind.False ? h.GetBoolean() : null;
            return new ListadoDelProveedor(recursos, hayMas);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // ---------- transporte ----------

    private enum Transporte
    {
        Respondio,

        /// <summary>Consta que la petición no salió: falla de nombre o de conexión antes de abrirla (§6.3).</summary>
        NoAbrio,

        /// <summary>Cualquier falla después de abrir la conexión: no se sabe.</summary>
        Incierto,
    }

    /// <summary>
    /// Lee la llave para esta llamada (nunca se guarda en el adaptador) y comprueba el ambiente: primero la credencial cifrada de la empresa (IT-592) y, si no hay, el archivo configurado.
    /// El problema no lleva nada de la llave.
    /// </summary>
    private async Task<(string? Llave, string? Problema)> PrepararAsync(string ambiente, ReferenciaDeEnvio? referencia, string? emisorRfc, CancellationToken c)
    {
        if (!string.Equals(ambiente, AmbientesFiscales.Pruebas, StringComparison.Ordinal))
        {
            return (null, "El proveedor está configurado solo para el ambiente de pruebas.");
        }

        if (fuente is not null)
        {
            var (llave, problema) = await fuente.LeerAsync(referencia, emisorRfc, c);
            if (llave is not null || string.IsNullOrEmpty(opciones.ArchivoDeLlave))
            {
                return (llave, problema);
            }
        }

        return _llave.Leer();
    }

    private async Task<(Transporte, RespuestaDelProveedor?)> EnviarAsync(string llave, HttpMethod metodo, string ruta, byte[]? cuerpo, string? claveDeIdempotencia, CancellationToken c)
    {
        using var peticion = new HttpRequestMessage(metodo, ruta);
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", llave);
        if (claveDeIdempotencia is not null)
        {
            peticion.Headers.Add("Idempotency-Key", claveDeIdempotencia);
        }

        if (cuerpo is not null)
        {
            peticion.Content = new ByteArrayContent(cuerpo);
            peticion.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        }

        return await MandarAsync(peticion, c, cuerpo);
    }

    private async Task<(Transporte, RespuestaDelProveedor?)> MandarAsync(HttpRequestMessage peticion, CancellationToken c, byte[]? cuerpo = null)
    {
        var cronometro = Stopwatch.StartNew();
        var ruta = peticion.RequestUri?.IsAbsoluteUri == true && peticion.RequestUri.Host != opciones.UrlBase.Host ? "(liga de descarga)" : RutaSinConsulta(peticion.RequestUri);
        var sha = cuerpo is null ? "-" : Convert.ToHexStringLower(SHA256.HashData(cuerpo));
        try
        {
            using var respuesta = await _http.SendAsync(peticion, HttpCompletionOption.ResponseContentRead, c);
            var texto = await respuesta.Content.ReadAsStringAsync(c);
            var plazo = respuesta.Headers.RetryAfter switch
            {
                { Delta: { } delta } => delta,
                { Date: { } fecha } => fecha - reloj.Ahora,
                _ => (TimeSpan?)null,
            };
            var repetida = respuesta.Headers.TryGetValues("Idempotency-Replayed", out var v) && v.Any(x => string.Equals(x, "true", StringComparison.OrdinalIgnoreCase));
            Llamada(peticion.Method.Method, ruta, (int)respuesta.StatusCode, cronometro.ElapsedMilliseconds, sha);
            return (Transporte.Respondio, new RespuestaDelProveedor((int)respuesta.StatusCode, texto, plazo is { } p && p < TimeSpan.Zero ? TimeSpan.Zero : plazo, repetida));
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError is HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError)
        {
            Falla(peticion.Method.Method, ruta, "sin conexión", cronometro.ElapsedMilliseconds, sha);
            return (Transporte.NoAbrio, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            Falla(peticion.Method.Method, ruta, ex.GetType().Name, cronometro.ElapsedMilliseconds, sha);
            return (Transporte.Incierto, null);
        }
    }

    private static string RutaSinConsulta(Uri? uri)
    {
        var texto = uri?.OriginalString ?? string.Empty;
        var corte = texto.IndexOf('?', StringComparison.Ordinal);
        return corte < 0 ? texto : texto[..corte];
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "CFDI Express {Metodo} {Ruta}: {Codigo} en {Milisegundos} ms (SHA-256 {Sha})")]
    private partial void Llamada(string metodo, string ruta, int codigo, long milisegundos, string sha);

    [LoggerMessage(Level = LogLevel.Warning, Message = "CFDI Express {Metodo} {Ruta}: {Falla} en {Milisegundos} ms (SHA-256 {Sha})")]
    private partial void Falla(string metodo, string ruta, string falla, long milisegundos, string sha);

    [LoggerMessage(Level = LogLevel.Warning, Message = "CFDI Express devolvió un id de {Largo} caracteres; no cabe en proveedor_documento_id ({Maximo}, largo real pendiente de dato) y no se guarda.")]
    private partial void IdDemasiadoLargo(int largo, int maximo);
}
