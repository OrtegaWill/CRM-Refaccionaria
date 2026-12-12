using Plataforma.Compartido;

namespace Plataforma.Taller.Dominio;

/// <summary>Lo que falta resolver de una línea para cancelar la orden (BR-TAL-017): lo consumido que no se devolvió ni se clasificó.</summary>
public sealed record LineaSinClasificar(Guid LineaId, string Codigo, decimal Consumida, decimal SinClasificar);

/// <summary>Una línea cuyo consumo no alcanza para lo que se quiere clasificar (BR-TAL-021): <c>disponible</c> = consumida − ya clasificada.</summary>
public sealed record LineaQueExcede(Guid LineaId, decimal Consumida, decimal Disponible, decimal Pedida);

/// <summary>Un renglón del cuerpo de «clasificar consumo», tal como llega.</summary>
public sealed record ConsumoPorClasificar(Guid? LineaId, decimal? Cantidad, string? Clasificacion, string? Motivo);

/// <summary>Una actividad de la orden, en lo que importa para cancelar: su clase, su estado y si ya corrió alguna vez.</summary>
public sealed record ActividadParaCancelar(Guid Id, string Clase, string Estado, bool Iniciada);

/// <summary>
/// Reglas puras de cancelar la orden y de clasificar lo que no regresa (SPEC-TAL-001 §6 «Cancelar», filas 19 a 21 de la tabla B; SPEC-TAL-004 §6.1 punto 9; IT-531, OC-16).
/// Cancelar no mueve existencia: solo suelta lo reservado. Lo entregado se devuelve (SPEC-TAL-003) o se clasifica como garantía, cortesía o cargo interno; mientras falte, 422 <c>BR-TAL-017</c>.
/// </summary>
public static class Cancelacion
{
    public const int MotivoMinimo = 5;
    public const int MotivoMaximo = 300;
    public const int MotivoDeConsumoMaximo = 300;

    /// <summary>El documento de las dos autorizaciones (cancelar con límite 0 y consumo no cobrado): la orden.</summary>
    public const string DocumentoDeAutorizacion = "tal.orden";

    /// <summary>Clasificaciones del consumo no cobrado: en JSON en camelCase, en la base con guion bajo (BR-TAL-021).</summary>
    public static readonly IReadOnlyDictionary<string, string> Clasificaciones = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["garantia"] = "garantia",
        ["cortesia"] = "cortesia",
        ["cargoInterno"] = "cargo_interno",
    };

    public static string ClasificacionApi(string guardada) => guardada == "cargo_interno" ? "cargoInterno" : guardada;

    /// <summary>Clasificar: la orden en <c>autorizada</c>, <c>en_espera_refaccion</c> o <c>en_proceso</c> (SPEC-TAL-004 §6.1 punto 9).</summary>
    public static bool AdmiteClasificar(string estadoDeOrden) => Refacciones.AdmiteSurtir(estadoDeOrden);

    /// <summary>Cancelar: los orígenes de las filas 19 a 21 de la tabla B.</summary>
    public static bool AdmiteCancelar(string estadoDeOrden) => TransicionesDeOrden.Existe(estadoDeOrden, EstadosDeOrden.Cancelada);

    /// <summary>
    /// Una actividad de trabajo (o retrabajo) que ya corrió y no se canceló, aunque esté pausada o terminada: con ella la orden no se cancela ni se clasifica (filas 20 y 21; UC-TAL-12 EX1).
    /// Mismo criterio que «sin actividad iniciada» al corregir una autorización (OC-15).
    /// </summary>
    public static bool ConTrabajoIniciado(IEnumerable<ActividadParaCancelar> actividades) =>
        actividades.Any(a => a.Clase is Actividades.Trabajo or Actividades.Retrabajo && a.Iniciada && a.Estado != Actividades.Cancelada);

    /// <summary>Por línea, lo consumido menos lo ya clasificado; debe ser cero en todas para cancelar (BR-TAL-017).</summary>
    public static IReadOnlyList<LineaSinClasificar> SinClasificar(IEnumerable<(Guid Id, string Codigo, decimal Consumida, decimal Clasificada)> lineas) =>
        [.. lineas.Where(l => l.Consumida - l.Clasificada > 0m).Select(l => new LineaSinClasificar(l.Id, l.Codigo, l.Consumida, l.Consumida - l.Clasificada))];

    /// <summary>Las líneas que pasan a <c>cancelada</c> al cancelar la orden: las propuestas y las autorizadas (las rechazadas, realizadas y canceladas se quedan como están).</summary>
    public static bool SeCancelaConLaOrden(string estadoDeLinea) => estadoDeLinea is LineasDeOrden.Propuesta or AutorizacionesDelCliente.Autorizada;

    /// <summary>Valida el cuerpo de «clasificar consumo» y junta todos los errores.</summary>
    public static List<DetalleError> ValidarConsumos(IReadOnlyList<ConsumoPorClasificar>? consumos)
    {
        var errores = new List<DetalleError>();
        if (consumos is null || consumos.Count == 0)
        {
            errores.Add(new DetalleError("consumos", "Es obligatorio: al menos una refacción por clasificar."));
            return errores;
        }

        for (var i = 0; i < consumos.Count; i++)
        {
            var c = consumos[i];
            if (c is null)
            {
                errores.Add(new DetalleError($"consumos[{i}]", "Es obligatorio."));
                continue;
            }

            if (c.LineaId is null || c.LineaId == Guid.Empty)
            {
                errores.Add(new DetalleError($"consumos[{i}].lineaId", "Es obligatoria."));
            }

            if (!Refacciones.CantidadValida(c.Cantidad))
            {
                errores.Add(new DetalleError($"consumos[{i}].cantidad", "Debe ser mayor que cero, con cuatro decimales como máximo."));
            }

            if (c.Clasificacion is null || !Clasificaciones.ContainsKey(c.Clasificacion))
            {
                errores.Add(new DetalleError($"consumos[{i}].clasificacion", "Debe ser garantia, cortesia o cargoInterno."));
            }

            var motivo = c.Motivo?.Trim();
            if (string.IsNullOrEmpty(motivo) || motivo.Length > MotivoDeConsumoMaximo)
            {
                errores.Add(new DetalleError($"consumos[{i}].motivo", $"Es obligatorio, hasta {MotivoDeConsumoMaximo} caracteres."));
            }
        }

        return errores;
    }

    /// <summary>
    /// BR-TAL-021: la suma clasificada de una línea (lo que ya tenía más lo de esta petición) no pasa de lo consumido. Devuelve las que exceden.
    /// </summary>
    public static IReadOnlyList<LineaQueExcede> Exceden(
        IReadOnlyDictionary<Guid, (decimal Consumida, decimal Clasificada)> lineas, IEnumerable<(Guid LineaId, decimal Cantidad)> pedidos) =>
        [.. pedidos.GroupBy(p => p.LineaId).Select(g =>
        {
            var (consumida, clasificada) = lineas[g.Key];
            var pedida = g.Sum(x => x.Cantidad);
            return new LineaQueExcede(g.Key, consumida, Math.Max(0m, consumida - clasificada), pedida);
        }).Where(l => l.Pedida > l.Disponible)];

    /// <summary>Con la orden abierta, una devolución no deja lo consumido por debajo de lo clasificado (SPEC-TAL-003 §6.1 punto 5; 422 <c>tal.devolucion.consumo_clasificado</c>).</summary>
    public static bool DevolucionRespetaLoClasificado(decimal consumida, decimal clasificada, decimal cantidad) => consumida - cantidad >= clasificada;
}
