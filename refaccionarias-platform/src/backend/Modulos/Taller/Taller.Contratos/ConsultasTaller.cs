using Plataforma.Core.Contratos;

namespace Plataforma.Taller.Contratos;

// Contrato de lectura que TAL publica para REP (SPEC-TAL-005 §5.2; IT-578, OC-30). Sin sesión: empresa y sucursales llegan en el alcance. No comprueba permisos: eso es de quien lo llama, incluido
// el de ver importes (`tal.importe.consultar`). Si el alcance trae SoloUsuarioId, solo cuentan las órdenes de las que ese usuario es asesor; ConCosto no aplica (aquí no hay costos).
// Las fórmulas son las PROPUESTAS en 06-modules/taller/README.md §8 y las valida el negocio antes de la aceptación (CP-REP-54).

/// <summary>Órdenes abiertas en un estado (en camelCase, como en las rutas de TAL).</summary>
public sealed record OrdenesPorEstado(string Estado, long Numero);

/// <summary>Una versión de presupuesto enviada y sin respuesta (también si ya venció). <c>Dias</c>: días de calendario de la sucursal desde su envío.</summary>
public sealed record PendienteDeAutorizacion(
    Guid PresupuestoId, Guid OrdenId, Guid SucursalId, string Folio, string Cliente, decimal Importe, string Moneda, DateTimeOffset EnviadoEn, int Dias);

/// <summary>Los pendientes, del más antiguo al más reciente, con su número e importe totales.</summary>
public sealed record PendientesDeAutorizacion(int Numero, decimal Importe, IReadOnlyList<PendienteDeAutorizacion> Elementos);

/// <summary><c>Razon</c> = <c>ATiempo</c> ÷ <c>ConFecha</c>; sin órdenes con fecha prometida es nula, no cero.</summary>
public sealed record CumplimientoDeFechas(long ATiempo, long ConFecha, decimal? Razon);

/// <summary>Indicador 11: órdenes de garantía abiertas en el periodo (sin las canceladas) y órdenes entregadas en él.</summary>
public sealed record ReingresosPorGarantia(long Reingresos, long Entregadas);

/// <summary>Indicadores 7 y 8: venta neta (sin impuestos) de las líneas de servicio (mano de obra) y de producto (refacciones) de los documentos nacidos de órdenes, y documentos distintos de cada una.</summary>
public sealed record IngresosDelTaller(decimal ManoDeObra, long DocumentosManoDeObra, decimal Refacciones, long DocumentosRefacciones);

/// <summary>Indicadores 1, 2, 7, 8, 10, 11 y 12 del taller.</summary>
public interface IConsultasTaller
{
    /// <summary>Indicador 1: órdenes en estado distinto de entregada y cancelada, por estado; solo los estados que tienen órdenes, en el orden del ciclo de vida.</summary>
    Task<IReadOnlyList<OrdenesPorEstado>> OrdenesAbiertasAsync(AlcanceDeReporte alcance, CancellationToken cancelacion);

    /// <summary>Indicador 2: órdenes que pasaron a terminada por primera vez dentro del periodo.</summary>
    Task<long> OrdenesTerminadasAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, CancellationToken cancelacion);

    /// <summary>Indicador 10: órdenes en presupuestada y complementarios enviados y sin respuesta; un renglón por versión.</summary>
    Task<PendientesDeAutorizacion> PendientesDeAutorizacionAsync(AlcanceDeReporte alcance, CancellationToken cancelacion);

    /// <summary>
    /// Indicador 12: de las órdenes que llegaron por primera vez a lista para entrega en el periodo y tenían fecha prometida en ese momento, cuántas llegaron en o antes de ese día (fecha local de
    /// su sucursal).
    /// </summary>
    Task<CumplimientoDeFechas> CumplimientoDeFechasAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, CancellationToken cancelacion);

    /// <summary>
    /// Indicador 11: órdenes de tipo garantía creadas en el periodo y no canceladas, y órdenes (de cualquier tipo) entregadas en el periodo; cada orden cuenta una vez.
    /// </summary>
    Task<ReingresosPorGarantia> ReingresosPorGarantiaAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, CancellationToken cancelacion);

    /// <summary>
    /// Indicadores 7 y 8: ingresos de los documentos de venta nacidos de órdenes en el periodo, con la venta neta del reporte de ventas (cancelaciones y devoluciones restan en su propia fecha, DEC-160 y DEC-161).
    /// Mano de obra = líneas de servicio; refacciones = líneas de producto; los cargos libres (concepto) no cuentan en ninguno.
    /// </summary>
    Task<IngresosDelTaller> IngresosAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, CancellationToken cancelacion);
}
