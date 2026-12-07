using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Plataforma.Compartido;
using Plataforma.Fiscal.Aplicacion.Cola;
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

    /// <summary>202 <c>stamping</c> (SPEC-FIS-002 §6.3): crea el recurso sin timbrar y contesta <c>NoSeSabe</c> con su id. Timbra cuando la prueba llama a <see cref="ProveedorSimulado.TerminarTimbrado"/>.</summary>
    Timbrando,

    /// <summary>Recurso con <c>needsReconciliation</c>: <c>NoSeSabe</c> con su id hasta que la prueba llama a <see cref="ProveedorSimulado.Conciliar"/>.</summary>
    NecesitaConciliacion,

    /// <summary>429 con <c>Retry-After</c>: <c>NoDisponible</c> con <see cref="ProveedorSimulado.ReintentarDespues"/>; no procesa la petición.</summary>
    LimiteDePeticiones,

    /// <summary>409 <c>request_in_flight</c>: <c>NoSeSabe</c>, sin timbrar.</summary>
    EnProceso,

    /// <summary>422 <c>idempotency_key_reuse</c>: <c>NoSeSabe</c> con atención, sin timbrar.</summary>
    ClaveReutilizada,

    /// <summary>500 o 503 sin haber timbrado: <c>NoSeSabe</c>.</summary>
    ErrorInterno,

    /// <summary>500 que sí timbró (R2): timbra y contesta <c>NoSeSabe</c> sin id.</summary>
    ErrorInternoQueTimbra,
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
    private readonly Dictionary<string, Recurso> _recursos = [];
    private readonly Dictionary<string, List<SolicitudDeTimbrado>> _solicitudes = [];
    private readonly Dictionary<string, int> _posts = [];
    private readonly Dictionary<string, int> _consultas = [];
    private int _siguienteId;

    public string Clave => ClaveDelSimulador;

    public bool EsDeDesarrollo => true;

    public CapacidadesDeProveedor Capacidades =>
        new(SellaElEmisor: true, ConsultaPorReferencia, TamanoMaximoXml: 10 * 1024 * 1024, ConsultaReceptor: false, RechazoDefinitivo, DescuentoPorConcepto);

    /// <summary>D-07 (SPEC-FIS-002 §6.8): falso por omisión, como el proveedor real mientras no lo confirme por escrito (DF-03).</summary>
    public bool RechazoDefinitivo { get; set; }

    /// <summary>SPEC-FIS-002 §6.1.1: verdadero por omisión (el armado de SPEC-FIS-001); falso imita a un proveedor sin descuento por concepto.</summary>
    public bool DescuentoPorConcepto { get; set; } = true;

    /// <summary>Si es verdadero, cada respuesta con recurso trae su id opaco (T-H5) y una solicitud con id se contesta consultando el recurso, nunca con otro <c>POST</c>.</summary>
    public bool IdDelProveedor { get; set; }

    /// <summary>Vigencia de la clave de idempotencia (§6.2.1). Con valor, una solicitud sin id con la clave vencida no se reenvía: se busca por referencia (la serie y el folio del simulador).</summary>
    public TimeSpan? VigenciaDeClave { get; set; }

    /// <summary>Margen técnico de la vigencia (T-H6).</summary>
    public TimeSpan MargenDeClave { get; set; }

    /// <summary>La búsqueda de una clave vencida se corta a media paginación: <c>NoSeSabe</c>, nunca «ninguna».</summary>
    public bool BusquedaIncompleta { get; set; }

    /// <summary><c>Retry-After</c> de <see cref="GuionDeTimbrado.LimiteDePeticiones"/>.</summary>
    public TimeSpan ReintentarDespues { get; set; } = TimeSpan.FromMinutes(1);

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

    /// <summary>Cuántas veces llegó un <c>POST</c> de timbrado de esa referencia (sin contar consultas ni búsquedas).</summary>
    public int Posts(ReferenciaDeEnvio referencia)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        lock (_candado)
        {
            return _posts.GetValueOrDefault(referencia.Valor);
        }
    }

    /// <summary>Cuántas consultas por id o búsquedas por clave vencida hubo de esa referencia.</summary>
    public int Consultas(ReferenciaDeEnvio referencia)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        lock (_candado)
        {
            return _consultas.GetValueOrDefault(referencia.Valor);
        }
    }

    /// <summary>Las solicitudes recibidas de una referencia, en orden (clave, id y primer envío incluidos).</summary>
    public IReadOnlyList<SolicitudDeTimbrado> Solicitudes(ReferenciaDeEnvio referencia)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        lock (_candado)
        {
            return _solicitudes.TryGetValue(referencia.Valor, out var lista) ? [.. lista] : [];
        }
    }

    /// <summary>Un recurso <see cref="GuionDeTimbrado.Timbrando"/> de la referencia termina de timbrarse.</summary>
    public void TerminarTimbrado(ReferenciaDeEnvio referencia) => Resolver(referencia, EstadoDelRecursoSimulado.Timbrando);

    /// <summary>Un recurso <see cref="GuionDeTimbrado.NecesitaConciliacion"/> de la referencia se concilia y queda timbrado.</summary>
    public void Conciliar(ReferenciaDeEnvio referencia) => Resolver(referencia, EstadoDelRecursoSimulado.Conciliando);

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
        lock (_candado)
        {
            Obtener(_recibidos, s.Referencia.Valor).Add(bytes);
            ObtenerLista(_solicitudes, s.Referencia.Valor).Add(s);
        }

        // SPEC-FIS-002 §6.2.1: con id se consulta; sin id y con la clave vencida se busca. Ninguno de los dos es un POST ni gasta un guion.
        if (IdDelProveedor && !string.IsNullOrEmpty(s.ProveedorDocumentoId))
        {
            return Consultar(s.Referencia, s.ProveedorDocumentoId);
        }

        if (VigenciaDeClave is { } vigencia
            && ConsultaAntesDeReenviar.Decidir(null, s.ClavePrimerEnvioEn, reloj.Ahora, vigencia, MargenDeClave) == PasoAntesDeEnviar.Buscar)
        {
            return BuscarPorClaveVencida(s.Referencia);
        }

        GuionDeTimbrado? guion;
        lock (_candado)
        {
            _posts[s.Referencia.Valor] = _posts.GetValueOrDefault(s.Referencia.Valor) + 1;
            guion = _guiones.TryGetValue(s.Referencia.Valor, out var cola) && cola.Count > 0 ? cola.Dequeue() : null;
        }

        switch (guion)
        {
            case GuionDeTimbrado.LimiteDePeticiones:
                return new ResultadoDeTimbrado.NoDisponible("429 rate_limited (simulado).", ReintentarDespues);
            case GuionDeTimbrado.EnProceso:
                return new ResultadoDeTimbrado.NoSeSabe("409 request_in_flight (simulado).");
            case GuionDeTimbrado.ClaveReutilizada:
                return new ResultadoDeTimbrado.NoSeSabe("422 idempotency_key_reuse (simulado): los bytes cambiaron con la misma clave.", RequiereAtencion: true);
            case GuionDeTimbrado.ErrorInterno:
                return new ResultadoDeTimbrado.NoSeSabe("500 internal_error (simulado).");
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

        if (guion is GuionDeTimbrado.Timbrando or GuionDeTimbrado.NecesitaConciliacion)
        {
            var id = NuevoRecurso(s.Referencia, bytes, guion == GuionDeTimbrado.Timbrando ? EstadoDelRecursoSimulado.Timbrando : EstadoDelRecursoSimulado.Conciliando, null);
            return new ResultadoDeTimbrado.NoSeSabe(guion == GuionDeTimbrado.Timbrando ? "202 stamping (simulado)." : "needsReconciliation (simulado).") { ProveedorDocumentoId = id };
        }

        var resultado = ConId(Timbrar(s.Referencia, bytes));
        if (resultado is not ResultadoDeTimbrado.Timbrado timbrado)
        {
            return resultado;
        }

        return guion switch
        {
            GuionDeTimbrado.TimbraYCorta => throw new IOException("La conexión se cortó antes de contestar (simulado)."),
            GuionDeTimbrado.ErrorInternoQueTimbra => new ResultadoDeTimbrado.NoSeSabe("500 internal_error (simulado)."),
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

    private static List<T> ObtenerLista<T>(Dictionary<string, List<T>> mapa, string clave)
    {
        if (!mapa.TryGetValue(clave, out var lista))
        {
            lista = [];
            mapa[clave] = lista;
        }

        return lista;
    }

    private string NuevoRecurso(ReferenciaDeEnvio referencia, byte[] bytes, EstadoDelRecursoSimulado estado, Timbre? timbre)
    {
        lock (_candado)
        {
            var id = "sim_" + (++_siguienteId).ToString("D6", CultureInfo.InvariantCulture);
            _recursos[id] = new Recurso(referencia.Valor, bytes) { Estado = estado, Timbre = timbre };
            return id;
        }
    }

    /// <summary>Con <see cref="IdDelProveedor"/>, el timbrado o «ya timbrado» lleva el id del recurso de ese folio fiscal (uno por folio).</summary>
    private ResultadoDeTimbrado ConId(ResultadoDeTimbrado resultado)
    {
        if (!IdDelProveedor)
        {
            return resultado;
        }

        lock (_candado)
        {
            var timbre = resultado switch
            {
                ResultadoDeTimbrado.Timbrado t => _porUuid.Values.FirstOrDefault(x => x.Xml.AsSpan().SequenceEqual(t.Xml.Span)),
                ResultadoDeTimbrado.YaTimbrado { Uuid: { } u } => _porUuid.GetValueOrDefault(u),
                _ => null,
            };
            if (timbre is null)
            {
                return resultado;
            }

            var id = _recursos.FirstOrDefault(r => ReferenceEquals(r.Value.Timbre, timbre)).Key;
            id ??= NuevoRecursoSinCandado(timbre);
            return resultado with { ProveedorDocumentoId = id };
        }
    }

    private string NuevoRecursoSinCandado(Timbre timbre)
    {
        var id = "sim_" + (++_siguienteId).ToString("D6", CultureInfo.InvariantCulture);
        _recursos[id] = new Recurso(timbre.Referencia, timbre.Xml) { Estado = EstadoDelRecursoSimulado.Timbrado, Timbre = timbre };
        return id;
    }

    /// <summary>§6.2.1 paso 2 (tabla): el recurso se traduce con la regla pura, como lo hará el adaptador.</summary>
    private ResultadoDeTimbrado Consultar(ReferenciaDeEnvio referencia, string id)
    {
        Recurso? recurso;
        lock (_candado)
        {
            _consultas[referencia.Valor] = _consultas.GetValueOrDefault(referencia.Valor) + 1;
            recurso = _recursos.GetValueOrDefault(id);
        }

        var estado = recurso is null || recurso.Referencia != referencia.Valor
            ? EstadoDelRecurso.NoReconocido
            : recurso.Estado == EstadoDelRecursoSimulado.Timbrado ? EstadoDelRecurso.Timbrado : EstadoDelRecurso.Timbrando;
        return ConsultaAntesDeReenviar.TrasConsulta(estado, recurso?.Estado == EstadoDelRecursoSimulado.Conciliando) switch
        {
            AccionTrasConsulta.DescargarYVerificar => new ResultadoDeTimbrado.Timbrado(recurso!.Timbre!.Xml) { ProveedorDocumentoId = id },
            AccionTrasConsulta.NoReconocidoConAtencion => new ResultadoDeTimbrado.NoSeSabe("404: el recurso no es de esta referencia (simulado).", RequiereAtencion: true),
            _ => new ResultadoDeTimbrado.NoSeSabe("El recurso sigue en proceso (simulado).") { ProveedorDocumentoId = id },
        };
    }

    /// <summary>§6.2.1 paso 4: búsqueda completa; la referencia hace las veces de serie y folio.</summary>
    private ResultadoDeTimbrado BuscarPorClaveVencida(ReferenciaDeEnvio referencia)
    {
        List<RenglonDeBusqueda> renglones;
        lock (_candado)
        {
            _consultas[referencia.Valor] = _consultas.GetValueOrDefault(referencia.Valor) + 1;
            renglones = [.. _porUuid.Values.Where(t => t.Referencia == referencia.Valor).Select(t => new RenglonDeBusqueda(_recursos.FirstOrDefault(r => ReferenceEquals(r.Value.Timbre, t)).Key ?? NuevoRecursoSinCandado(t), "SIM", t.Referencia, "SIM", 1m))];
        }

        return ConsultaAntesDeReenviar.Clasificar(renglones, !BusquedaIncompleta, new ComprobanteBuscado("SIM", referencia.Valor, "SIM", 1m)) switch
        {
            DesenlaceDeBusqueda.Una una => Consultar(referencia, una.ProveedorDocumentoId),
            DesenlaceDeBusqueda.Ninguna => new ResultadoDeTimbrado.NoSeSabe(ConsultaAntesDeReenviar.MotivoClaveVencida, RequiereAtencion: true),
            DesenlaceDeBusqueda.Varias => new ResultadoDeTimbrado.NoSeSabe(ConsultaAntesDeReenviar.MotivoPosibleDuplicado, RequiereAtencion: true),
            _ => new ResultadoDeTimbrado.NoSeSabe("La búsqueda se cortó a media paginación (simulado)."),
        };
    }

    private void Resolver(ReferenciaDeEnvio referencia, EstadoDelRecursoSimulado desde)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        Recurso? recurso;
        lock (_candado)
        {
            recurso = _recursos.Values.FirstOrDefault(r => r.Referencia == referencia.Valor && r.Estado == desde);
        }

        if (recurso is null)
        {
            throw new InvalidOperationException("No hay un recurso en ese estado para la referencia (simulado).");
        }

        var r = Timbrar(referencia, recurso.Bytes);
        lock (_candado)
        {
            recurso.Timbre = r switch
            {
                ResultadoDeTimbrado.Timbrado t => _porUuid.Values.First(x => x.Xml.AsSpan().SequenceEqual(t.Xml.Span)),
                ResultadoDeTimbrado.YaTimbrado { Uuid: { } u } => _porUuid[u],
                _ => throw new InvalidOperationException("El recurso no se pudo timbrar (simulado)."),
            };
            recurso.Estado = EstadoDelRecursoSimulado.Timbrado;
        }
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
        var timbre = new Timbre(uuid, timbrado, referencia.Valor);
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

    private enum EstadoDelRecursoSimulado
    {
        Timbrando,
        Conciliando,
        Timbrado,
    }

    private sealed class Recurso(string referencia, byte[] bytes)
    {
        public string Referencia { get; } = referencia;

        public byte[] Bytes { get; } = bytes;

        public EstadoDelRecursoSimulado Estado { get; set; }

        public Timbre? Timbre { get; set; }
    }

    private sealed class Timbre(string uuid, byte[] xml, string referencia)
    {
        public string Uuid { get; } = uuid;

        public string Referencia { get; } = referencia;

        public byte[] Xml { get; } = xml;

        public EstadoSimulado Estado { get; set; }

        public DateTimeOffset? CanceladoEn { get; set; }
    }
}
