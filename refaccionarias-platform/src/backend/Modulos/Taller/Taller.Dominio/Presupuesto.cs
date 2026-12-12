using Plataforma.Compartido;

namespace Plataforma.Taller.Dominio;

/// <summary>Valores del hallazgo de diagnóstico (SPEC-TAL-002 §6.1 punto 2). Se guardan así y viajan igual (son una sola palabra).</summary>
public static class Hallazgos
{
    public const int DescripcionMaxima = 1000;
    public const int MotivoMaximo = 300;
    public const string Abierto = "abierto";
    public const string Atendido = "atendido";
    public const string Descartado = "descartado";
    public const string Recomendacion = "recomendacion";
    public const string Diagnostico = "diagnostico";

    public static IReadOnlyList<string> Gravedades { get; } = ["baja", "media", "alta"];

    public static IReadOnlyList<string> Clases { get; } = ["necesario", Recomendacion];

    /// <summary>Hallazgos se registran desde <c>en_diagnostico</c> hasta <c>en_control_calidad</c>, sin <c>rechazada</c> (SPEC-TAL-002 §6.1 punto 4).</summary>
    public static bool AdmiteEstadoDeOrden(string estado) =>
        estado is EstadosDeOrden.EnDiagnostico or EstadosDeOrden.Presupuestada or EstadosDeOrden.Autorizada or EstadosDeOrden.EnEsperaRefaccion or EstadosDeOrden.EnProceso
            or EstadosDeOrden.EnControlCalidad;

    /// <summary>Forma de alta y cambio: descripción de 1 a 1000, gravedad y clase de sus listas. Junta todos los errores.</summary>
    public static List<DetalleError> Validar(string? descripcion, string? gravedad, string? clase)
    {
        var errores = new List<DetalleError>();
        if (string.IsNullOrWhiteSpace(descripcion) || descripcion.Trim().Length > DescripcionMaxima)
        {
            errores.Add(new DetalleError("descripcion", $"Es obligatoria y admite hasta {DescripcionMaxima} caracteres."));
        }

        if (gravedad is null || !Gravedades.Contains(gravedad))
        {
            errores.Add(new DetalleError("gravedad", "Debe ser baja, media o alta."));
        }

        if (clase is null || !Clases.Contains(clase))
        {
            errores.Add(new DetalleError("clase", "Debe ser necesario o recomendacion."));
        }

        return errores;
    }
}

/// <summary>Tipos y estados de la línea de la orden (SPEC-TAL-001, modelo común C y D; SPEC-TAL-002 §6.1 punto 4).</summary>
public static class LineasDeOrden
{
    public const int DescripcionMaxima = 200;
    public const string Refaccion = "refaccion";
    public const string ManoObra = "mano_obra";
    public const string Concepto = "concepto";
    public const string Propuesta = "propuesta";
    public const string Cancelada = "cancelada";
    public const string MotivoRetiro = "Retirada del presupuesto";

    /// <summary>El tipo como viaja (<c>manoObra</c>) al tipo como se guarda (<c>mano_obra</c>); nulo si no es uno de los tres de E2.</summary>
    public static string? TipoGuardado(string? tipoApi) => tipoApi switch
    {
        "refaccion" => Refaccion,
        "manoObra" => ManoObra,
        "concepto" => Concepto,
        _ => null,
    };

    /// <summary>El tipo de concepto de CAT que exige cada tipo de línea.</summary>
    public static string TipoDeConcepto(string tipo) => tipo switch
    {
        Refaccion => "producto",
        ManoObra => "servicio",
        _ => "concepto",
    };

    /// <summary>
    /// Forma de una línea del borrador (SPEC-TAL-002 §6.1 punto 4, tabla de tipos). Refacción y concepto exigen <c>conceptoId</c> y no admiten precio convenido
    /// (<c>tal.linea.precio_no_admitido</c>); la mano de obra de catálogo admite un precio convenido mayor que cero; la libre (sin concepto) exige descripción y precio.
    /// Devuelve el error de regla, o nulo si la forma es correcta.
    /// </summary>
    public static ErrorRegla? ValidarForma(string? tipoApi, Guid? conceptoId, string? descripcion, decimal? cantidad, decimal? precioConvenido, decimal? descuentoManual, int? tiempoEstimadoMin)
    {
        var tipo = TipoGuardado(tipoApi);
        var errores = new List<DetalleError>();
        if (tipo is null)
        {
            errores.Add(new DetalleError("tipo", "Debe ser refaccion, manoObra o concepto."));
        }

        if (cantidad is not > 0m)
        {
            errores.Add(new DetalleError("cantidad", "Debe ser mayor que cero."));
        }

        if (descripcion is { } d && (string.IsNullOrWhiteSpace(d) || d.Trim().Length > DescripcionMaxima))
        {
            errores.Add(new DetalleError("descripcion", $"Si se envía, admite de 1 a {DescripcionMaxima} caracteres."));
        }

        if (tiempoEstimadoMin is < 0)
        {
            errores.Add(new DetalleError("tiempoEstimadoMin", "No puede ser negativo."));
        }

        if (descuentoManual is < 0m or > 100m)
        {
            errores.Add(new DetalleError("descuentoManual", "Es un porcentaje de 0 a 100."));
        }

        var libre = tipo == ManoObra && conceptoId is null;
        if (tipo is Refaccion or Concepto && conceptoId is null)
        {
            errores.Add(new DetalleError("conceptoId", "Es obligatorio en este tipo de línea."));
        }

        if (tipo == ManoObra && precioConvenido is <= 0m)
        {
            errores.Add(new DetalleError("precioConvenido", "Debe ser mayor que cero."));
        }

        if (libre)
        {
            if (descripcion is null)
            {
                errores.Add(new DetalleError("descripcion", "Es obligatoria en la mano de obra libre."));
            }

            if (precioConvenido is null)
            {
                errores.Add(new DetalleError("precioConvenido", "Es obligatorio en la mano de obra libre."));
            }
        }

        if (errores.Count > 0)
        {
            return ErroresTaller.DatosInvalidos(errores);
        }

        return tipo is Refaccion or Concepto && precioConvenido is not null ? ErroresTaller.PrecioNoAdmitido() : null;
    }
}

/// <summary>Estados de una versión del presupuesto y en qué estado de la orden nace cada una (SPEC-TAL-002 §6.1 punto 4, «Crear versión»).</summary>
public static class Presupuestos
{
    public const string Borrador = "borrador";
    public const string Enviado = "enviado";
    public const string Reemplazado = "reemplazado";
    public const string Descartado = "descartado";
    public const int ObservacionesMaximo = 1000;
    public const int MotivoMaximo = 300;
    public const int VigenciaMaxima = 365;
    public const string DocumentoDeAutorizacion = "tal.presupuesto";

    /// <summary>
    /// El principal nace en <c>recibida</c> (C1) o <c>en_diagnostico</c> vacío (OC-09), en <c>presupuestada</c> con las líneas de la versión enviada y en <c>rechazada</c> (C2) con las
    /// rechazadas (OC-10). El complementario, solo en <c>autorizada</c>, <c>en_proceso</c> o <c>en_espera_refaccion</c> (OC-13). Otro estado o el indicador equivocado: 409
    /// <c>tal.presupuesto.estado_no_valido</c>.
    /// </summary>
    public static bool AdmiteCrear(string estadoDeOrden, bool esComplementario) => esComplementario
        ? AdmiteComplementario(estadoDeOrden)
        : estadoDeOrden is EstadosDeOrden.Recibida or EstadosDeOrden.EnDiagnostico or EstadosDeOrden.Presupuestada or EstadosDeOrden.Rechazada;

    /// <summary>Los estados de una orden ya autorizada: en ellos nace y se autoriza un complementario, y se corrige una autorización (SPEC-TAL-002 §6.1 punto 4; §6.4).</summary>
    public static bool AdmiteComplementario(string estadoDeOrden) => estadoDeOrden is EstadosDeOrden.Autorizada or EstadosDeOrden.EnProceso or EstadosDeOrden.EnEsperaRefaccion;

    /// <summary>Se descarta un borrador, o un complementario enviado sin respuesta. El principal enviado no: se rechaza, se reemplaza o se cancela la orden (SPEC-TAL-002 §6.1 punto 4).</summary>
    public static bool AdmiteDescartar(string estado, bool esComplementario) => estado == Borrador || (esComplementario && estado == Enviado);

    /// <summary>Los días de <c>tal.presupuesto_vigencia_dias</c> (entero de 1 a 365); nulo si está vacío o no es válido: sin él no se envía.</summary>
    public static int? DiasDeVigencia(string? valor) =>
        int.TryParse(valor, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var dias) && dias is >= 1 and <= VigenciaMaxima ? dias : null;

    /// <summary>Último día vigente: hoy cuenta como el primero (SPEC-TAL-002 §6.1 punto 1). Con 1 día vale solo hoy.</summary>
    public static DateOnly VigenteHasta(DateOnly hoyLocal, int dias) => hoyLocal.AddDays(dias - 1);

    /// <summary>«Vencido» no es un estado: es un enviado cuyo último día vigente ya pasó en la fecha local de la sucursal (el último día todavía vale).</summary>
    public static bool Vencido(string estado, DateOnly? vigenteHasta, DateOnly hoyLocal) => estado == Enviado && vigenteHasta is { } v && v < hoyLocal;

    /// <summary>
    /// Mano de obra bajo el mínimo de CAT (BR-TAL-014): el porcentaje por debajo, a 4 decimales, o nulo si no hay mínimo o el precio aplicado no queda por debajo. Igual al mínimo no pide nada.
    /// </summary>
    public static decimal? PorcentajeBajoMinimo(decimal precioAplicado, decimal? precioMinimo) =>
        precioMinimo is { } minimo && minimo > 0m && precioAplicado < minimo ? Math.Round((minimo - precioAplicado) * 100m / minimo, 4, MidpointRounding.AwayFromZero) : null;
}

/// <summary>
/// La decisión del cliente sobre una versión enviada (SPEC-TAL-002 §6.1 punto 4, «Autorizar»; IT-519, OC-11). Reglas puras: cobertura de las líneas, coherencia del resultado y evidencia
/// según el medio (BR-TAL-004; N1, N4 y N5 con su recomendación).
/// </summary>
public static class AutorizacionesDelCliente
{
    public const string Total = "total";
    public const string Parcial = "parcial";
    public const string Rechazo = "rechazo";
    public const string Presencial = "presencial";
    public const string Telefono = "telefono";
    public const string Mensaje = "mensaje";
    public const string Autorizada = "autorizada";
    public const string Rechazada = "rechazada";
    public const int AutorizoMinimo = 3;
    public const int AutorizoMaximo = 200;
    public const int ObservacionesMaximo = 1000;

    /// <summary>Las versiones del presupuesto tras la decisión.</summary>
    public const string PresupuestoAutorizado = "autorizado";
    public const string PresupuestoRechazado = "rechazado";

    public static IReadOnlyList<string> Resultados { get; } = [Total, Parcial, Rechazo];

    private static readonly string[] MediosConocidos = [Presencial, Telefono, Mensaje];

    /// <summary>Los medios de <c>tal.autorizacion_medios</c> (claves separadas por coma). Solo los tres de E2: la liga es V1 y no se admite aunque se escriba.</summary>
    public static IReadOnlyList<string> Medios(string? parametro) =>
        [.. (parametro ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(m => MediosConocidos.Contains(m, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal)];

    /// <summary>El resultado que corresponde a las listas: con las dos, parcial; solo autorizadas, total; solo rechazadas, rechazo.</summary>
    public static string? ResultadoDe(int autorizadas, int rechazadas) =>
        autorizadas > 0 && rechazadas > 0 ? Parcial : autorizadas > 0 ? Total : rechazadas > 0 ? Rechazo : null;

    /// <summary>Toda línea de la versión en una lista y solo en una, ninguna ajena, y el resultado coherente con ellas. Vacía si cumple.</summary>
    public static List<DetalleError> Cobertura(IReadOnlyCollection<Guid> deLaVersion, IReadOnlyList<Guid> autorizadas, IReadOnlyList<Guid> rechazadas, string resultado)
    {
        ArgumentNullException.ThrowIfNull(deLaVersion);
        ArgumentNullException.ThrowIfNull(autorizadas);
        ArgumentNullException.ThrowIfNull(rechazadas);
        var errores = new List<DetalleError>();
        var todas = autorizadas.Concat(rechazadas).ToList();
        var repetidas = todas.GroupBy(i => i).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (repetidas.Count > 0)
        {
            errores.Add(new DetalleError("lineasAutorizadas", $"Una línea va en una sola lista: {string.Join(", ", repetidas)}."));
        }

        var ajenas = todas.Distinct().Where(i => !deLaVersion.Contains(i)).ToList();
        if (ajenas.Count > 0)
        {
            errores.Add(new DetalleError("lineasAutorizadas", $"No son líneas de esta versión: {string.Join(", ", ajenas)}."));
        }

        var faltan = deLaVersion.Where(i => !todas.Contains(i)).ToList();
        if (faltan.Count > 0)
        {
            errores.Add(new DetalleError("lineasRechazadas", $"Toda línea de la versión se autoriza o se rechaza; faltan: {string.Join(", ", faltan)}."));
        }

        if (errores.Count == 0 && ResultadoDe(autorizadas.Count, rechazadas.Count) != resultado)
        {
            errores.Add(new DetalleError("resultado", "No corresponde a las líneas: total si todas se autorizan, rechazo si ninguna, parcial si hay de las dos."));
        }

        return errores;
    }

    /// <summary>
    /// Quién autoriza (3 a 200 caracteres, sin validarlo contra una lista: N4), el medio entre los del parámetro y la evidencia que pide: presencial, el archivo de la firma si
    /// <c>tal.autorizacion_exigir_firma</c>; mensaje, la captura; teléfono, una nota en <c>observaciones</c> (N5). Vacía si cumple.
    /// </summary>
    public static List<DetalleError> Evidencia(string? autorizo, string? medio, IReadOnlyList<string> medios, bool exigirFirma, Guid? evidenciaArchivoId, string? observaciones)
    {
        ArgumentNullException.ThrowIfNull(medios);
        var errores = new List<DetalleError>();
        var nombre = autorizo?.Trim();
        if (nombre is null || nombre.Length is < AutorizoMinimo or > AutorizoMaximo)
        {
            errores.Add(new DetalleError("autorizo", $"Es obligatorio: el nombre de quien autoriza, de {AutorizoMinimo} a {AutorizoMaximo} caracteres."));
        }

        if (medio is null || !medios.Contains(medio, StringComparer.Ordinal))
        {
            errores.Add(new DetalleError("medio", $"Debe ser uno de los medios configurados: {string.Join(", ", medios)}."));
            return errores;
        }

        if (medio == Presencial && exigirFirma && evidenciaArchivoId is null)
        {
            errores.Add(new DetalleError("evidenciaArchivoId", "La autorización presencial exige el archivo de la firma."));
        }
        else if (medio == Mensaje && evidenciaArchivoId is null)
        {
            errores.Add(new DetalleError("evidenciaArchivoId", "La autorización por mensaje exige la captura del mensaje."));
        }
        else if (medio == Telefono && string.IsNullOrWhiteSpace(observaciones))
        {
            errores.Add(new DetalleError("observaciones", "La autorización por teléfono exige una nota de lo conversado."));
        }

        return errores;
    }
}

/// <summary>Una línea de la versión que se corrige: su estado vivo, la decisión que tenía, la nueva, su consumo neto, si tiene una sustituta viva que heredó su autorización y si tiene una actividad iniciada (OC-15).</summary>
public sealed record LineaPorCorregir(Guid Id, string Estado, string DecisionAnterior, string DecisionNueva, decimal Consumida, bool ConSustitutaViva, bool ConActividadIniciada = false)
{
    public bool Cambia => !string.Equals(DecisionAnterior, DecisionNueva, StringComparison.Ordinal);
}

/// <summary>
/// La corrección de una autorización (SPEC-TAL-002 §6.1 punto 4, «Corregir»; MC §C; IT-526, OC-13): no edita nada, registra otra autorización. Reglas puras.
/// </summary>
public static class CorreccionesDeAutorizacion
{
    public const int MotivoMaximo = 300;
    public const string Realizada = "realizada";

    /// <summary>
    /// Las líneas que traen una decisión distinta y no la admiten: ya <c>realizada</c> o <c>cancelada</c>, con sustituta viva, o (de autorizada a rechazada) con consumo neto distinto
    /// de cero. Vacía si la corrección procede. Las que no cambian nunca bloquean.
    /// </summary>
    public static IReadOnlyList<Guid> ConTrabajo(IEnumerable<LineaPorCorregir> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        return [.. lineas.Where(l => l.Cambia && (l.Estado is Realizada or LineasDeOrden.Cancelada || l.ConSustitutaViva
            || (l.DecisionNueva == AutorizacionesDelCliente.Rechazada && (l.Consumida != 0m || l.ConActividadIniciada)))).Select(l => l.Id)];
    }

    /// <summary>
    /// ¿Queda alguna línea autorizada en la orden? Cuenta las <c>autorizada</c> y <c>realizada</c> de toda la orden después de aplicar los cambios de la corrección.
    /// </summary>
    public static bool QuedaAlgunaAutorizada(IEnumerable<(Guid Id, string Estado)> lineasDeLaOrden, IReadOnlyCollection<Guid> pasanARechazada, IReadOnlyCollection<Guid> pasanAAutorizada)
    {
        ArgumentNullException.ThrowIfNull(lineasDeLaOrden);
        ArgumentNullException.ThrowIfNull(pasanARechazada);
        ArgumentNullException.ThrowIfNull(pasanAAutorizada);
        return pasanAAutorizada.Count > 0
            || lineasDeLaOrden.Any(l => l.Estado is AutorizacionesDelCliente.Autorizada or Realizada && !pasanARechazada.Contains(l.Id));
    }
}

/// <summary>
/// Las cantidades de surtido de una refacción autorizada que maneja existencias y la decisión de espera (SPEC-TAL-001, modelo común B: una sola fórmula para las cuatro especificaciones).
/// </summary>
public static class SurtidoDeOrden
{
    /// <summary><c>pendiente = autorizada − consumida − no requerida</c>: lo que falta entregar; nunca es negativo.</summary>
    public static decimal Pendiente(decimal autorizada, decimal consumida, decimal noRequerida) => Math.Max(0m, autorizada - consumida - noRequerida);

    /// <summary><c>faltante = pendiente − reservada</c> (<c>porSurtir</c>); lo que ya no se requiere no falta.</summary>
    public static decimal Faltante(decimal pendiente, decimal reservada) => Math.Max(0m, pendiente - reservada);

    /// <summary>
    /// El total que se pasa a <c>ReservarAsync</c>: todo lo entregado sin restar devoluciones (lo consumido de su reserva en INV) más lo pendiente. Siempre el total, también al
    /// autorizar y al corregir, porque INV no descuenta las devoluciones de lo consumido.
    /// </summary>
    public static decimal ObjetivoDeReserva(decimal consumidoDeLaReserva, decimal pendiente) => consumidoDeLaReserva + pendiente;

    /// <summary>
    /// <c>RevisarEspera</c> (filas 8, 10 y 11): con faltante, de <c>autorizada</c> o <c>en_proceso</c> a <c>en_espera_refaccion</c>; sin faltante, de <c>en_espera_refaccion</c> a
    /// <c>en_proceso</c> (CP-TAL-68), aunque nadie haya empezado. En otro caso, nulo: el estado no cambia.
    /// </summary>
    public static string? DestinoDeEspera(string estado, bool hayFaltante) => estado switch
    {
        EstadosDeOrden.Autorizada or EstadosDeOrden.EnProceso when hayFaltante => EstadosDeOrden.EnEsperaRefaccion,
        EstadosDeOrden.EnEsperaRefaccion when !hayFaltante => EstadosDeOrden.EnProceso,
        _ => null,
    };
}
