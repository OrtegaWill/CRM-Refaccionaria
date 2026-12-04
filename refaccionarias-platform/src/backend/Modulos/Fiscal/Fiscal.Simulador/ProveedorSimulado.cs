using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Plataforma.Compartido;
using Plataforma.Fiscal.Aplicacion.Proveedores;
using Plataforma.Fiscal.Dominio.Validacion;

namespace Plataforma.Fiscal.Simulador;

/// <summary>Lo que el simulador hace en la siguiente llamada de timbrado de una referencia, en lugar de timbrar normalmente.</summary>
public enum GuionDeTimbrado
{
    /// <summary>Timbra y corta antes de contestar: el timbre queda y la respuesta es una excepción (CP-FIS-61).</summary>
    TimbraYCorta,

    /// <summary>Contesta tarde: espera <see cref="ProveedorSimulado.Demora"/> antes de timbrar.</summary>
    ContestaTarde,

    /// <summary>Timbra y devuelve bytes que no son XML.</summary>
    TimbraYDevuelveBasura,

    /// <summary>Timbra y devuelve un XML cuyo <c>SelloCFD</c> no es el del emisor (CP-FIS-67).</summary>
    DevuelveOtroSello,

    /// <summary>Cuenta sin timbres: <c>CuentaDetenida</c> sin timbrar (CP-FIS-66).</summary>
    CuentaSinTimbres,

    /// <summary>Consta que la petición no salió.</summary>
    SinRed,

    /// <summary>El proveedor contestó que no procesó la petición.</summary>
    NoDisponible,

    /// <summary>Respuesta con un código que el adaptador no reconoce.</summary>
    CodigoDesconocido,

    /// <summary>Rechazo por datos, categoría <c>Otra</c>.</summary>
    Rechaza,

    /// <summary>Rechazo por fecha (más de 72 horas).</summary>
    RechazaPorFecha,
}

/// <summary>Cómo responde el simulador a la siguiente cancelación de un folio fiscal.</summary>
public enum GuionDeCancelacion
{
    /// <summary>Cancela de inmediato con acuse.</summary>
    Acepta,

    /// <summary>Queda en proceso hasta que la prueba llame a <see cref="ProveedorSimulado.ResolverAceptacion"/>.</summary>
    ConAceptacion,

    /// <summary>El proveedor rechaza la solicitud.</summary>
    Rechaza,

    /// <summary>Nunca contesta más que «en proceso».</summary>
    Silencio,

    /// <summary>Cancela y corta antes de contestar.</summary>
    RespuestaPerdida,
}

/// <summary>
/// Simulador del proveedor de timbrado (SPEC-FIS-001 §6.1 punto 8), clave <c>simulado</c>. Solo para desarrollo y pruebas: vive en este proyecto aparte (candado 1), se declara
/// de desarrollo (candado 2), solo timbra en ambiente <c>simulado</c> (candado 3) y ese ambiente no se elige en pantalla (candado 4). Valida el XML recibido contra el esquema,
/// guarda lo recibido y cuenta cuántas veces timbró cada referencia: es el instrumento de las pruebas de no duplicar. Reenviar los mismos bytes contesta <c>YaTimbrado</c>
/// (punto 2, regla 3). Todos los datos que inventa (folio fiscal, certificado y RFC del proveedor) son ficticios.
/// </summary>
public sealed class ProveedorSimulado(IReloj reloj) : IProveedorTimbrado
{
    public const string ClaveDelSimulador = "simulado";

    /// <summary>RFC genérico de prueba como proveedor de certificación ficticio.</summary>
    public const string RfcDelProveedor = "AAA010101AAA";

    /// <summary>Número de certificado ficticio del SAT.</summary>
    public const string CertificadoDelSat = "00000000000000000001";

    public const string EspacioDelTimbre = "http://www.sat.gob.mx/TimbreFiscalDigital";

    private readonly Lock _candado = new();
    private readonly Dictionary<string, Queue<GuionDeTimbrado>> _guiones = [];
    private readonly Dictionary<string, Queue<GuionDeCancelacion>> _guionesDeCancelacion = [];
    private readonly Dictionary<string, List<byte[]>> _recibidos = [];
    private readonly Dictionary<string, int> _timbres = [];
    private readonly Dictionary<string, Timbre> _porHuella = [];
    private readonly Dictionary<string, Timbre> _ultimoPorReferencia = [];
    private readonly Dictionary<string, Timbre> _porUuid = [];
    private readonly ConcurrentDictionary<string, int> _cancelaciones = new();

    public string Clave => ClaveDelSimulador;

    public bool EsDeDesarrollo => true;

    public CapacidadesDeProveedor Capacidades => new(SellaElEmisor: true, ConsultaPorReferencia, TamanoMaximoXml: 10 * 1024 * 1024, ConsultaReceptor: false);

    /// <summary>Si es falso, <see cref="BuscarAsync"/> contesta <c>NoAdmitido</c>.</summary>
    public bool ConsultaPorReferencia { get; set; } = true;

    /// <summary>Sin red para todas las llamadas: consta que nada salió.</summary>
    public bool SinRed { get; set; }

    /// <summary>Cuenta sin timbres para todas las llamadas de timbrado y prueba.</summary>
    public bool CuentaSinTimbres { get; set; }

    /// <summary>Espera de <see cref="GuionDeTimbrado.ContestaTarde"/>.</summary>
    public TimeSpan Demora { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>Programa, en orden, lo que harán las siguientes llamadas de timbrado de una referencia. Agotados los guiones, timbra normalmente.</summary>
    public void Programar(ReferenciaDeEnvio referencia, params GuionDeTimbrado[] guiones)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        ArgumentNullException.ThrowIfNull(guiones);
        lock (_candado)
        {
            var cola = Obtener(_guiones, referencia.Valor);
            foreach (var g in guiones)
            {
                cola.Enqueue(g);
            }
        }
    }

    /// <summary>Programa lo que harán las siguientes cancelaciones de un folio fiscal. Sin guion, acepta.</summary>
    public void ProgramarCancelacion(string uuid, params GuionDeCancelacion[] guiones)
    {
        ArgumentNullException.ThrowIfNull(uuid);
        ArgumentNullException.ThrowIfNull(guiones);
        lock (_candado)
        {
            var cola = Obtener(_guionesDeCancelacion, uuid);
            foreach (var g in guiones)
            {
                cola.Enqueue(g);
            }
        }
    }

    /// <summary>Cuántas veces timbró el simulador esa referencia. Más de una es un duplicado.</summary>
    public int VecesTimbrado(ReferenciaDeEnvio referencia)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        lock (_candado)
        {
            return _timbres.GetValueOrDefault(referencia.Valor);
        }
    }

    /// <summary>Cuántas solicitudes de cancelación surtieron efecto para ese folio fiscal.</summary>
    public int VecesCancelado(string uuid) => _cancelaciones.GetValueOrDefault(uuid);

    /// <summary>Los XML recibidos para una referencia, en orden de llegada.</summary>
    public IReadOnlyList<byte[]> Recibidos(ReferenciaDeEnvio referencia)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        lock (_candado)
        {
            return _recibidos.TryGetValue(referencia.Valor, out var lista) ? [.. lista] : [];
        }
    }

    /// <summary>El receptor acepta o rechaza una cancelación que quedó en proceso.</summary>
    public void ResolverAceptacion(string uuid, bool acepta)
    {
        lock (_candado)
        {
            if (_porUuid.TryGetValue(uuid, out var t) && t.Estado == EstadoSimulado.CancelacionEnProceso)
            {
                t.Estado = acepta ? EstadoSimulado.Cancelado : EstadoSimulado.CancelacionRechazada;
                if (acepta)
                {
                    t.CanceladoEn = reloj.Ahora;
                    _cancelaciones.AddOrUpdate(uuid, 1, (_, n) => n + 1);
                }
            }
        }
    }

    public async Task<ResultadoDeTimbrado> TimbrarAsync(SolicitudDeTimbrado s, CancellationToken c)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (SinRed)
        {
            return new ResultadoDeTimbrado.NoEnviado("Sin red (simulado).");
        }

        var bytes = s.Xml.ToArray();
        GuionDeTimbrado? guion;
        lock (_candado)
        {
            Obtener(_recibidos, s.Referencia.Valor).Add(bytes);
            guion = _guiones.TryGetValue(s.Referencia.Valor, out var cola) && cola.Count > 0 ? cola.Dequeue() : null;
        }

        switch (guion)
        {
            case GuionDeTimbrado.SinRed:
                return new ResultadoDeTimbrado.NoEnviado("Sin red (simulado).");
            case GuionDeTimbrado.NoDisponible:
                return new ResultadoDeTimbrado.NoDisponible("Servicio no disponible (simulado).");
            case GuionDeTimbrado.CuentaSinTimbres:
                return new ResultadoDeTimbrado.CuentaDetenida("Cuenta sin timbres (simulado).");
            case GuionDeTimbrado.Rechaza:
                return new ResultadoDeTimbrado.Rechazado("SIM-301", "Rechazo programado (simulado).", CategoriaDeRechazo.Otra);
            case GuionDeTimbrado.RechazaPorFecha:
                return new ResultadoDeTimbrado.Rechazado("SIM-401", "Fecha fuera de plazo (simulado).", CategoriaDeRechazo.Fecha);
            case GuionDeTimbrado.CodigoDesconocido:
                throw new InvalidOperationException("Código de respuesta desconocido (simulado).");
            case GuionDeTimbrado.ContestaTarde:
                await Task.Delay(Demora, c).ConfigureAwait(false);
                break;
        }

        if (CuentaSinTimbres)
        {
            return new ResultadoDeTimbrado.CuentaDetenida("Cuenta sin timbres (simulado).");
        }

        // Candado 3: solo timbra en ambiente simulado. Detiene la cola en lugar de rechazar, para no liberar el documento.
        if (!string.Equals(s.Ambiente, AmbientesFiscales.Simulado, StringComparison.Ordinal))
        {
            return new ResultadoDeTimbrado.CuentaDetenida("El simulador solo timbra en ambiente simulado.");
        }

        if (!SHA256.HashData(bytes).AsSpan().SequenceEqual(s.Sha256.Span))
        {
            return new ResultadoDeTimbrado.Rechazado("SIM-101", "La huella no corresponde al XML (simulado).", CategoriaDeRechazo.Otra);
        }

        var resultado = Timbrar(s.Referencia, bytes);
        if (resultado is not ResultadoDeTimbrado.Timbrado timbrado)
        {
            return resultado;
        }

        return guion switch
        {
            GuionDeTimbrado.TimbraYCorta => throw new IOException("La conexión se cortó antes de contestar (simulado)."),
            GuionDeTimbrado.TimbraYDevuelveBasura => new ResultadoDeTimbrado.Timbrado(Encoding.UTF8.GetBytes("<<respuesta ilegible>>")),
            GuionDeTimbrado.DevuelveOtroSello => new ResultadoDeTimbrado.Timbrado(ConOtroSello(timbrado.Xml.ToArray())),
            _ => timbrado,
        };
    }

    public Task<ResultadoDeBusqueda> BuscarAsync(ReferenciaDeEnvio r, CancellationToken c)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (SinRed)
        {
            return Task.FromResult<ResultadoDeBusqueda>(new ResultadoDeBusqueda.NoSeSabe("Sin red (simulado)."));
        }

        if (!ConsultaPorReferencia)
        {
            return Task.FromResult<ResultadoDeBusqueda>(new ResultadoDeBusqueda.NoAdmitido());
        }

        lock (_candado)
        {
            return Task.FromResult<ResultadoDeBusqueda>(_ultimoPorReferencia.TryGetValue(r.Valor, out var t)
                ? new ResultadoDeBusqueda.Encontrado(t.Xml)
                : new ResultadoDeBusqueda.NoExiste());
        }
    }

    public Task<ResultadoDeCancelacion> CancelarAsync(SolicitudDeCancelacion s, CancellationToken c)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (SinRed)
        {
            return Task.FromResult<ResultadoDeCancelacion>(new ResultadoDeCancelacion.NoEnviado("Sin red (simulado)."));
        }

        GuionDeCancelacion guion;
        lock (_candado)
        {
            if (!_porUuid.TryGetValue(s.Uuid, out var t))
            {
                return Task.FromResult<ResultadoDeCancelacion>(new ResultadoDeCancelacion.Rechazada("SIM-501", "Folio fiscal no encontrado (simulado)."));
            }

            switch (t.Estado)
            {
                case EstadoSimulado.Cancelado:
                    return Task.FromResult<ResultadoDeCancelacion>(new ResultadoDeCancelacion.Cancelado(Acuse(s.Uuid)));
                case EstadoSimulado.CancelacionEnProceso:
                    return Task.FromResult<ResultadoDeCancelacion>(new ResultadoDeCancelacion.EnProceso());
            }

            guion = _guionesDeCancelacion.TryGetValue(s.Uuid, out var cola) && cola.Count > 0 ? cola.Dequeue() : GuionDeCancelacion.Acepta;
            switch (guion)
            {
                case GuionDeCancelacion.Rechaza:
                    return Task.FromResult<ResultadoDeCancelacion>(new ResultadoDeCancelacion.Rechazada("SIM-502", "Cancelación rechazada (simulado)."));
                case GuionDeCancelacion.ConAceptacion:
                case GuionDeCancelacion.Silencio:
                    t.Estado = EstadoSimulado.CancelacionEnProceso;
                    return Task.FromResult<ResultadoDeCancelacion>(new ResultadoDeCancelacion.EnProceso());
            }

            t.Estado = EstadoSimulado.Cancelado;
            t.CanceladoEn = reloj.Ahora;
            _cancelaciones.AddOrUpdate(s.Uuid, 1, (_, n) => n + 1);
        }

        return guion == GuionDeCancelacion.RespuestaPerdida
            ? throw new IOException("La conexión se cortó antes de contestar (simulado).")
            : Task.FromResult<ResultadoDeCancelacion>(new ResultadoDeCancelacion.Cancelado(Acuse(s.Uuid)));
    }

    public Task<ResultadoDeEstado> ConsultarEstadoAsync(DatosDeConsulta d, CancellationToken c)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (SinRed)
        {
            return Task.FromResult<ResultadoDeEstado>(new ResultadoDeEstado.NoSeSabe("Sin red (simulado)."));
        }

        lock (_candado)
        {
            ResultadoDeEstado estado = !_porUuid.TryGetValue(d.Uuid, out var t)
                ? new ResultadoDeEstado.NoEncontrado()
                : t.Estado switch
                {
                    EstadoSimulado.CancelacionEnProceso => new ResultadoDeEstado.CancelacionEnProceso(),
                    EstadoSimulado.CancelacionRechazada => new ResultadoDeEstado.CancelacionRechazada(),
                    EstadoSimulado.Cancelado => new ResultadoDeEstado.Cancelado(t.CanceladoEn ?? reloj.Ahora),
                    _ => new ResultadoDeEstado.Vigente(),
                };
            return Task.FromResult(estado);
        }
    }

    public Task<ResultadoDeDescarga> DescargarAsync(string uuid, TipoDeArchivo tipo, CancellationToken c)
    {
        ArgumentNullException.ThrowIfNull(uuid);
        if (SinRed)
        {
            return Task.FromResult<ResultadoDeDescarga>(new ResultadoDeDescarga.NoSeSabe("Sin red (simulado)."));
        }

        lock (_candado)
        {
            ResultadoDeDescarga r = !_porUuid.TryGetValue(uuid, out var t)
                ? new ResultadoDeDescarga.NoExiste()
                : tipo == TipoDeArchivo.Xml
                    ? new ResultadoDeDescarga.Archivo(t.Xml)
                    : t.Estado == EstadoSimulado.Cancelado ? new ResultadoDeDescarga.Archivo(Acuse(uuid)) : new ResultadoDeDescarga.NoDisponibleAun();
            return Task.FromResult(r);
        }
    }

    public Task<ResultadoDePrueba> ProbarAsync(CancellationToken c) =>
        Task.FromResult<ResultadoDePrueba>(SinRed
            ? new ResultadoDePrueba.NoSeSabe("Sin red (simulado).")
            : CuentaSinTimbres ? new ResultadoDePrueba.CuentaDetenida("Cuenta sin timbres (simulado).") : new ResultadoDePrueba.Correcta());

    private static Queue<T> Obtener<T>(Dictionary<string, Queue<T>> mapa, string clave)
    {
        if (!mapa.TryGetValue(clave, out var cola))
        {
            cola = new Queue<T>();
            mapa[clave] = cola;
        }

        return cola;
    }

    private static List<byte[]> Obtener(Dictionary<string, List<byte[]>> mapa, string clave)
    {
        if (!mapa.TryGetValue(clave, out var lista))
        {
            lista = [];
            mapa[clave] = lista;
        }

        return lista;
    }

    private static XDocument? Leer(byte[] bytes)
    {
        var ajustes = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        try
        {
            using var lector = XmlReader.Create(new MemoryStream(bytes), ajustes);
            return XDocument.Load(lector, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static byte[] Acuse(string uuid) => Encoding.UTF8.GetBytes($"<Acuse simulado=\"true\" UUID=\"{uuid}\" />");

    private static byte[] ConOtroSello(byte[] timbrado)
    {
        var doc = Leer(timbrado)!;
        var tfd = doc.Descendants(XName.Get("TimbreFiscalDigital", EspacioDelTimbre)).Single();
        var otro = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes("otro sello")));
        tfd.SetAttributeValue("SelloCFD", otro);
        doc.Root!.SetAttributeValue("Sello", otro);
        return Escribir(doc);
    }

    private static byte[] Escribir(XDocument doc)
    {
        using var memoria = new MemoryStream();
        using (var escritor = XmlWriter.Create(memoria, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false }))
        {
            doc.Save(escritor);
        }

        return memoria.ToArray();
    }

    private ResultadoDeTimbrado Timbrar(ReferenciaDeEnvio referencia, byte[] bytes)
    {
        var huella = Convert.ToHexString(SHA256.HashData(bytes));
        lock (_candado)
        {
            // Punto 2, regla 3: el proveedor no certifica dos veces el mismo documento.
            if (_porHuella.TryGetValue(huella, out var previo))
            {
                return new ResultadoDeTimbrado.YaTimbrado(previo.Uuid, previo.Xml);
            }
        }

        var doc = Leer(bytes);
        if (doc?.Root is null)
        {
            return new ResultadoDeTimbrado.Rechazado("SIM-102", "El XML no está bien formado (simulado).", CategoriaDeRechazo.Otra);
        }

        var errores = ValidadorDeEsquema.Validar(Encoding.UTF8.GetString(bytes));
        if (errores.Count > 0)
        {
            return new ResultadoDeTimbrado.Rechazado("SIM-103", "No cumple el esquema (simulado): " + errores[0].Mensaje, CategoriaDeRechazo.Otra);
        }

        var sello = (string?)doc.Root.Attribute("Sello");
        if (string.IsNullOrEmpty(sello) || sello == "AA==")
        {
            return new ResultadoDeTimbrado.Rechazado("SIM-104", "El comprobante no está sellado (simulado).", CategoriaDeRechazo.Certificado);
        }

        var uuid = Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture).ToUpperInvariant();
        var fecha = reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        var selloSat = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes($"||1.1|{uuid}|{fecha}|{RfcDelProveedor}|{sello}|{CertificadoDelSat}||")));
        XNamespace cfdi = doc.Root.Name.Namespace;
        XNamespace tfd = EspacioDelTimbre;
        var complemento = doc.Root.Element(cfdi + "Complemento");
        if (complemento is null)
        {
            complemento = new XElement(cfdi + "Complemento");
            doc.Root.Add(complemento);
        }

        complemento.Add(new XElement(
            tfd + "TimbreFiscalDigital",
            new XAttribute(XNamespace.Xmlns + "tfd", EspacioDelTimbre),
            new XAttribute("Version", "1.1"),
            new XAttribute("UUID", uuid),
            new XAttribute("FechaTimbrado", fecha),
            new XAttribute("RfcProvCertif", RfcDelProveedor),
            new XAttribute("SelloCFD", sello),
            new XAttribute("NoCertificadoSAT", CertificadoDelSat),
            new XAttribute("SelloSAT", selloSat)));
        var timbrado = Escribir(doc);
        var timbre = new Timbre(uuid, timbrado);
        lock (_candado)
        {
            if (_porHuella.TryGetValue(huella, out var carrera))
            {
                return new ResultadoDeTimbrado.YaTimbrado(carrera.Uuid, carrera.Xml);
            }

            _porHuella[huella] = timbre;
            _porUuid[uuid] = timbre;
            _ultimoPorReferencia[referencia.Valor] = timbre;
            _timbres[referencia.Valor] = _timbres.GetValueOrDefault(referencia.Valor) + 1;
        }

        return new ResultadoDeTimbrado.Timbrado(timbrado);
    }

    private enum EstadoSimulado
    {
        Vigente,
        CancelacionEnProceso,
        CancelacionRechazada,
        Cancelado,
    }

    private sealed class Timbre(string uuid, byte[] xml)
    {
        public string Uuid { get; } = uuid;

        public byte[] Xml { get; } = xml;

        public EstadoSimulado Estado { get; set; }

        public DateTimeOffset? CanceladoEn { get; set; }
    }
}
