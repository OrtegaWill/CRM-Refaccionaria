using Plataforma.Compartido;

namespace Plataforma.Taller.Dominio;

/// <summary>Una condición de cierre evaluada (SPEC-TAL-004 §6.1 punto 5). Lo que falla lleva a qué apunta: líneas, actividades, la ronda de calidad o el código de VEN.</summary>
public sealed record CondicionDeCierre(
    string Condicion, bool Cumple, IReadOnlyList<Guid>? Lineas = null, IReadOnlyList<Guid>? Actividades = null, int? Ronda = null, string? Codigo = null);

/// <summary>Una línea de la orden para las condiciones y la cantidad a cobrar. <see cref="NoCobrada"/> es lo ya clasificado (filas de <c>tal_consumo_no_cobrado</c>).</summary>
public sealed record LineaParaCierre(Guid Id, string Tipo, string Estado, decimal Autorizada, decimal Consumida, decimal NoCobrada);

/// <summary>Todo lo que deciden las condiciones de cierre, ya leído por quien llama (la orden, sus líneas, actividades, INV, calidad y VEN).</summary>
public sealed record EntradaDeCondiciones(
    string EstadoOrden,
    IReadOnlyList<LineaParaCierre> Lineas,
    IReadOnlyList<Guid> ActividadesAbiertas,
    IReadOnlyList<Guid> LineasConReservaViva,
    int? UltimaRonda,
    string? ResultadoUltimaRonda,
    bool ComplementarioPendiente,
    string? CodigoNoVendible,
    IReadOnlyList<Guid> LineasNoVendibles,
    bool NuevoCierre = false);

/// <summary>Una línea para el cobro complementario: lo que ya cobran los cierres vigentes y lo consumido (que ya descuenta lo reingresado).</summary>
public sealed record LineaParaComplementario(Guid Id, string Tipo, string Estado, decimal Consumida, decimal Cobrada);

/// <summary>
/// Condiciones de cierre y cantidad a cobrar (SPEC-TAL-004 §6.1 puntos 3 y 5, BR-TAL-011; SPEC-TAL-001 OC-18; IT-538). Reglas puras: la misma función decide el
/// <c>GET …/condiciones-cierre</c> y el cierre (<c>VerificarCondicionesCierre</c>).
/// </summary>
public static class Cierre
{
    public const string LineasSinResolver = "lineas-sin-resolver";
    public const string ActividadesAbiertas = "actividades-abiertas";
    public const string ReservasVivas = "reservas-vivas";
    public const string CalidadSinAprobar = "calidad-sin-aprobar";
    public const string ComplementarioPendiente = "complementario-pendiente";
    public const string ConsumoSinClasificar = "consumo-sin-clasificar";
    public const string ConceptoNoVendible = "concepto-no-vendible";

    public const string Principal = "principal";
    public const string Complementario = "complementario";
    public const string Vigente = "vigente";
    public const string Reemplazado = "reemplazado";

    /// <summary>El origen con que VEN guarda el documento y los anticipos de la orden (modelo común A).</summary>
    public const string OrigenDeDocumento = "tal.orden";

    /// <summary>Filas 14 y 15 de la tabla B: el cierre principal sale de <c>en_control_calidad</c> o de <c>rechazada</c>. La fila 17 (nuevo cierre) la decide <see cref="AdmiteNuevoCierre"/>.</summary>
    public static bool AdmiteCerrar(string estadoDeOrden) => estadoDeOrden is EstadosDeOrden.EnControlCalidad or EstadosDeOrden.Rechazada;

    /// <summary>
    /// Fila 17 (IT-539): un nuevo cierre solo antes de la entrega y con el documento del principal vigente cancelado en VEN. Sin documento (nada que cobrar) no hay qué reemplazar.
    /// </summary>
    public static bool AdmiteNuevoCierre(string estadoDeOrden, bool documentoPrincipalCancelado) => estadoDeOrden == EstadosDeOrden.ListaEntrega && documentoPrincipalCancelado;

    /// <summary>El cobro complementario se emite antes o después de entregar (SPEC-TAL-004 §6.1 punto 6, «Después del cierre»).</summary>
    public static bool AdmiteComplementario(string estadoDeOrden) => estadoDeOrden is EstadosDeOrden.ListaEntrega or EstadosDeOrden.Entregada;

    /// <summary>Con la orden ya cerrada, repetir el cierre responde el vigente (AC-TAL-12).</summary>
    public static bool YaCerrada(string estadoDeOrden) => estadoDeOrden is EstadosDeOrden.ListaEntrega or EstadosDeOrden.Entregada;

    /// <summary>El cargo por diagnóstico de una orden rechazada: el único concepto que sigue <c>autorizada</c>; el cierre lo pasa a <c>realizada</c> (SPEC-TAL-002 §6.5).</summary>
    public static bool EsCargoPorDiagnostico(string estadoDeOrden, string tipo, string estadoDeLinea) =>
        estadoDeOrden == EstadosDeOrden.Rechazada && tipo == LineasDeOrden.Concepto && estadoDeLinea == AutorizacionesDelCliente.Autorizada;

    /// <summary>Entra al documento: realizada, o el cargo por diagnóstico. <c>rechazada</c> y <c>cancelada</c> no entran.</summary>
    public static bool EntraAlDocumento(string estadoDeOrden, LineaParaCierre l) =>
        l.Estado == Refacciones.Realizada || EsCargoPorDiagnostico(estadoDeOrden, l.Tipo, l.Estado);

    /// <summary>
    /// Lo que se cobra (§6.1 punto 3): en una refacción, lo consumido menos lo no cobrado (nunca lo autorizado); en la mano de obra y los conceptos, lo autorizado.
    /// </summary>
    public static decimal ACobrar(string tipo, decimal autorizada, decimal consumida, decimal noCobrada) =>
        tipo == LineasDeOrden.Refaccion ? Math.Max(0m, consumida - noCobrada) : autorizada;

    /// <summary>Las siete condiciones, en el orden de la especificación; todas se evalúan aunque falle la primera (AC-TAL-11).</summary>
    public static IReadOnlyList<CondicionDeCierre> Verificar(EntradaDeCondiciones e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var sinResolver = e.Lineas
            .Where(l => l.Estado is LineasDeOrden.Propuesta or AutorizacionesDelCliente.Autorizada && !EsCargoPorDiagnostico(e.EstadoOrden, l.Tipo, l.Estado))
            .Select(l => l.Id).ToList();
        var sinClasificar = e.Lineas
            .Where(l => !EntraAlDocumento(e.EstadoOrden, l) && l.Estado is not (LineasDeOrden.Propuesta or AutorizacionesDelCliente.Autorizada) && l.Consumida - l.NoCobrada > 0m)
            .Select(l => l.Id).ToList();
        // En un nuevo cierre (fila 17) la calidad ya se cumplió en el primero: en lista_entrega no se trabaja ni se revisa otra vez (y una orden rechazada nunca tuvo ronda).
        var calidad = e.NuevoCierre || e.EstadoOrden == EstadosDeOrden.Rechazada || e.ResultadoUltimaRonda == Calidad.Pasa;
        return
        [
            new(LineasSinResolver, sinResolver.Count == 0, sinResolver.Count == 0 ? null : sinResolver),
            new(ActividadesAbiertas, e.ActividadesAbiertas.Count == 0, Actividades: e.ActividadesAbiertas.Count == 0 ? null : e.ActividadesAbiertas),
            new(ReservasVivas, e.LineasConReservaViva.Count == 0, e.LineasConReservaViva.Count == 0 ? null : e.LineasConReservaViva),
            new(CalidadSinAprobar, calidad, Ronda: calidad ? null : e.UltimaRonda),
            new(ComplementarioPendiente, !e.ComplementarioPendiente),
            new(ConsumoSinClasificar, sinClasificar.Count == 0, sinClasificar.Count == 0 ? null : sinClasificar),
            new(ConceptoNoVendible, e.CodigoNoVendible is null, e.LineasNoVendibles.Count == 0 ? null : e.LineasNoVendibles, Codigo: e.CodigoNoVendible),
        ];
    }

    /// <summary>
    /// BR-TAL-021 en el cierre: cada línea pedida como no cobrada es una refacción que entra al documento, y lo ya clasificado más lo pedido no pasa de lo consumido.
    /// Devuelve los campos que fallan (línea ajena) y las líneas que exceden.
    /// </summary>
    public static (List<DetalleError> Ajenas, IReadOnlyList<LineaQueExcede> Exceden) ValidarNoCobrados(
        string estadoDeOrden, IReadOnlyDictionary<Guid, LineaParaCierre> lineas, IReadOnlyList<ConsumoPorClasificar> pedidos)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(pedidos);
        var ajenas = new List<DetalleError>();
        for (var i = 0; i < pedidos.Count; i++)
        {
            if (!lineas.TryGetValue(pedidos[i].LineaId!.Value, out var l) || l.Tipo != LineasDeOrden.Refaccion || !EntraAlDocumento(estadoDeOrden, l))
            {
                ajenas.Add(new DetalleError($"consumosNoCobrados[{i}].lineaId", "No es una refacción realizada de la orden: la mano de obra y los conceptos no se clasifican."));
            }
        }

        if (ajenas.Count > 0)
        {
            return (ajenas, []);
        }

        var exceden = Cancelacion.Exceden(lineas.Values.ToDictionary(l => l.Id, l => (l.Consumida, l.NoCobrada)), pedidos.Select(p => (p.LineaId!.Value, p.Cantidad!.Value)));
        return (ajenas, exceden);
    }

    /// <summary>
    /// El cobro complementario (DEC-266 (4)): solo refacciones realizadas de la orden, y por línea no más de <c>consumida − cobrada</c> (lo ya reingresado bajó la consumida y no se cobra).
    /// Devuelve los campos que fallan (línea ajena o repetida) y las líneas que exceden.
    /// </summary>
    public static (List<DetalleError> Ajenas, IReadOnlyList<LineaQueExcede> Exceden) ValidarComplementario(
        IReadOnlyDictionary<Guid, LineaParaComplementario> lineas, IReadOnlyList<(Guid LineaId, decimal Cantidad)> pedidas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(pedidas);
        var ajenas = new List<DetalleError>();
        var vistas = new HashSet<Guid>();
        for (var i = 0; i < pedidas.Count; i++)
        {
            if (!lineas.TryGetValue(pedidas[i].LineaId, out var l) || l.Tipo != LineasDeOrden.Refaccion || l.Estado != Refacciones.Realizada)
            {
                ajenas.Add(new DetalleError($"lineas[{i}].lineaId", "No es una refacción realizada de la orden: el complementario no sirve para trabajo nuevo."));
            }
            else if (!vistas.Add(l.Id))
            {
                ajenas.Add(new DetalleError($"lineas[{i}].lineaId", "La línea está repetida."));
            }
        }

        if (ajenas.Count > 0)
        {
            return (ajenas, []);
        }

        var exceden = pedidas
            .Select(p => (Linea: lineas[p.LineaId], p.Cantidad))
            .Where(x => x.Cantidad > x.Linea.Consumida - x.Linea.Cobrada)
            .Select(x => new LineaQueExcede(x.Linea.Id, x.Linea.Consumida, Math.Max(0m, x.Linea.Consumida - x.Linea.Cobrada), x.Cantidad))
            .ToList();
        return (ajenas, exceden);
    }
}
