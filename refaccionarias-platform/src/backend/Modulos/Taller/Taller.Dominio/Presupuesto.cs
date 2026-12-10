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
    /// rechazadas (OC-10). El complementario es de OC-13: hasta entonces responde 409 <c>tal.presupuesto.estado_no_valido</c>.
    /// </summary>
    public static bool AdmiteCrear(string estadoDeOrden, bool esComplementario) =>
        !esComplementario && estadoDeOrden is EstadosDeOrden.Recibida or EstadosDeOrden.EnDiagnostico or EstadosDeOrden.Presupuestada or EstadosDeOrden.Rechazada;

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
