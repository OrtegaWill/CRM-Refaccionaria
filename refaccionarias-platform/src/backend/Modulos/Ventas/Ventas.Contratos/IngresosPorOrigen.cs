using Plataforma.Core.Contratos;

namespace Plataforma.Ventas.Contratos;

// Contrato de lectura que VEN publica para quien necesite el ingreso de los documentos nacidos de un origen (IT-803; SPEC-REP-002 §5.3). El origen es un texto opaco: VEN no sabe qué es una orden.

/// <summary>Venta neta (sin impuestos) de las líneas de un tipo de concepto y los documentos distintos que las contienen en el periodo.</summary>
public sealed record IngresoPorTipoDeConcepto(string TipoConcepto, decimal VentaNeta, long Documentos);

/// <summary>Ingresos de los documentos de un origen. Sin sesión: el alcance llega como dato.</summary>
public interface IIngresosPorOrigen
{
    /// <summary>
    /// Documentos cuyo <c>origen_tipo</c> es <paramref name="origenTipo"/>, en el periodo y alcance dados, agrupados por el tipo de concepto de la línea. La venta neta es la del reporte de ventas: la venta
    /// cuenta por la fecha del documento y las cancelaciones y devoluciones restan en la suya (DEC-160, DEC-161).
    /// </summary>
    Task<IReadOnlyList<IngresoPorTipoDeConcepto>> PorTipoDeConceptoAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, string origenTipo, CancellationToken cancelacion);
}
