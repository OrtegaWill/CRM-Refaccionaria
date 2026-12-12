using Plataforma.Compartido;

namespace Plataforma.Taller.Dominio;

/// <summary>
/// Reglas puras de solicitar, entregar, devolver y ajustar lo requerido (SPEC-TAL-003 §6.1 puntos 1, 2, 4 y 5; IT-523, OC-12). Cuatro hechos distintos: autorizar reserva (OC-11), entregar
/// saca, devolver compensa y cobrar no mueve nada (regla dura 10). Las cantidades son las del modelo común B (<see cref="SurtidoDeOrden"/>).
/// </summary>
public static class Refacciones
{
    public const int NotaMaxima = 300;
    public const int MotivoMaximo = 300;
    public const string Entrega = "entrega";
    public const string Devolucion = "devolucion";
    public const string Danada = "danada";
    public const string Vendible = "vendible";
    public const string NoVendible = "no_vendible";
    public const string Realizada = "realizada";
    public const string TipoSalida = "salida_consumo_orden";
    public const string TipoEntrada = "entrada_devolucion_taller";
    public const string OrigenDeMovimiento = "tal.entrega_refaccion";

    /// <summary>Motivos de devolución: en JSON en camelCase, en la base con guion bajo.</summary>
    public static readonly IReadOnlyDictionary<string, string> Motivos = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["sobrante"] = "sobrante",
        ["equivocada"] = "equivocada",
        ["danada"] = Danada,
        ["noCorresponde"] = "no_corresponde",
    };

    public static readonly IReadOnlyDictionary<string, string> Condiciones = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["vendible"] = Vendible,
        ["noVendible"] = NoVendible,
    };

    public static string MotivoApi(string? guardado) => guardado == "no_corresponde" ? "noCorresponde" : guardado ?? string.Empty;

    public static string CondicionApi(string? guardada) => guardada == NoVendible ? "noVendible" : guardada ?? string.Empty;

    /// <summary>Solicitar, entregar y ajustar: la orden en <c>autorizada</c>, <c>en_proceso</c> o <c>en_espera_refaccion</c> (§6.1 punto 2).</summary>
    public static bool AdmiteSurtir(string estadoDeOrden) =>
        estadoDeOrden is EstadosDeOrden.Autorizada or EstadosDeOrden.EnProceso or EstadosDeOrden.EnEsperaRefaccion;

    /// <summary>Devolver: los tres de surtir y, solo sin reposición, <c>en_control_calidad</c>.</summary>
    public static bool AdmiteDevolver(string estadoDeOrden, bool reponer) =>
        AdmiteSurtir(estadoDeOrden) || (!reponer && estadoDeOrden == EstadosDeOrden.EnControlCalidad);

    /// <summary>La línea de refacción que se surte: autorizada; en control de calidad, también realizada (solo para devolver).</summary>
    public static bool LineaSurtible(string tipo, string estado, bool paraDevolverEnCalidad = false) =>
        tipo == LineasDeOrden.Refaccion && (estado == AutorizacionesDelCliente.Autorizada || (paraDevolverEnCalidad && estado == Realizada));

    /// <summary>BR-TAL-008: <c>consumida + no requerida + cantidad ≤ autorizada</c>.</summary>
    public static bool CabeEnLoAutorizado(decimal autorizada, decimal consumida, decimal noRequerida, decimal cantidad) => consumida + noRequerida + cantidad <= autorizada;

    /// <summary>BR-TAL-009: lo que queda de una entrega = su cantidad menos lo ya devuelto de ella.</summary>
    public static decimal Devolvible(decimal entregada, decimal yaDevuelta) => Math.Max(0m, entregada - yaDevuelta);

    /// <summary>Ajustar lo requerido: el valor absoluto va de cero a <c>autorizada − consumida</c>.</summary>
    public static decimal NoRequeridaMaxima(decimal autorizada, decimal consumida) => Math.Max(0m, autorizada - consumida);

    /// <summary>Todo lo autorizado quedó como no requerido y no se consumió nada: la línea pasa a <c>cancelada</c> con ese motivo.</summary>
    public static bool SeCancelaAlAjustar(decimal autorizada, decimal consumida, decimal noRequerida) => consumida == 0m && noRequerida >= autorizada;

    /// <summary>Cantidad positiva con cuatro decimales como máximo (DECIMAL(14,4)).</summary>
    public static bool CantidadValida(decimal? cantidad) => cantidad is { } c && c > 0m && c == decimal.Round(c, 4) && c < 10_000_000_000m;

    /// <summary>
    /// Validación del cuerpo de una devolución (§6.1 punto 4): motivo y condición de la lista, <c>reponer</c> obligatorio y sin valor por omisión, nota obligatoria si la pieza viene dañada,
    /// y la dañada siempre es no vendible (§6.1 punto 6: «Devolución danada, no_vendible»). Un destino solo con la pieza no vendible: la vendible regresa al almacén del que salió.
    /// </summary>
    public static List<DetalleError> ValidarDevolucion(string? motivo, string? condicion, bool? reponer, string? nota, Guid? almacenDestinoId)
    {
        var errores = new List<DetalleError>();
        var motivoGuardado = motivo is null ? null : Motivos.GetValueOrDefault(motivo);
        var condicionGuardada = condicion is null ? null : Condiciones.GetValueOrDefault(condicion);
        if (motivoGuardado is null)
        {
            errores.Add(new DetalleError("motivo", "Debe ser sobrante, equivocada, danada o noCorresponde."));
        }

        if (condicionGuardada is null)
        {
            errores.Add(new DetalleError("condicion", "Debe ser vendible o noVendible."));
        }

        if (reponer is null)
        {
            errores.Add(new DetalleError("reponer", "Es obligatorio: indique si hace falta otra pieza igual."));
        }

        if (motivoGuardado == Danada && string.IsNullOrWhiteSpace(nota))
        {
            errores.Add(new DetalleError("nota", "Es obligatoria si la pieza viene dañada."));
        }

        if (motivoGuardado == Danada && condicionGuardada == Vendible)
        {
            errores.Add(new DetalleError("condicion", "Una pieza dañada no es vendible."));
        }

        if (nota is { Length: > NotaMaxima })
        {
            errores.Add(new DetalleError("nota", $"Admite hasta {NotaMaxima} caracteres."));
        }

        if (almacenDestinoId is not null && condicionGuardada == Vendible)
        {
            errores.Add(new DetalleError("almacenDestinoId", "Una pieza vendible regresa al almacén del que salió."));
        }

        return errores;
    }
}
