using System.Text.Json.Serialization;
using Plataforma.Compartido;

namespace Plataforma.Ventas.Contratos;

/// <summary>Una línea a calcular. Con <see cref="PrecioManual"/> la línea no recibe descuento alguno (SPEC-VEN-001 duda N6); no puede traer los dos a la vez (BR-VEN-004).</summary>
public sealed record LineaACalcular(
    Guid? LineaId, Guid ConceptoId, decimal Cantidad, Guid? AlmacenId, decimal? PrecioManual, decimal? DescuentoManual, Guid? CotizacionLineaId);

/// <summary>Cuerpo de «Calcular». Sin <see cref="ClienteId"/> se usa el cliente «público en general» de la empresa (BR-TER-005). <see cref="IncluirExistencia"/> vale verdadero por omisión si INV está habilitado.</summary>
public sealed record CalcularPreciosPeticion(Guid? ClienteId, Guid? CotizacionId, IReadOnlyList<LineaACalcular> Lineas, bool? IncluirExistencia);

/// <summary>Una línea calculada. <c>existencia</c> y <c>faltante</c> se omiten cuando no aplican (no viajan en <c>null</c>). <see cref="Importe"/> es lo que paga el cliente por ella; <c>Base + Σ impuestos = Importe</c> siempre (BR-CAT-006, BR-CAT-007).</summary>
public sealed record LineaCalculada(
    Guid LineaId,
    Guid ConceptoId,
    string Tipo,
    string Codigo,
    string Nombre,
    UnidadCopiada Unidad,
    decimal Cantidad,
    Guid ListaPrecioId,
    decimal PrecioLista,
    IReadOnlyList<CandidatoDeDescuento> Descuentos,
    DescuentoElegido Descuento,
    decimal PrecioAplicado,
    decimal ImporteBruto,
    decimal Base,
    IReadOnlyList<ImpuestoCalculado> Impuestos,
    decimal Importe,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ExistenciaDeLinea? Existencia,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FaltanteDeLinea? Faltante,
    IReadOnlyList<ExcepcionPorAutorizar> RequiereAutorizacion,
    IReadOnlyList<AdvertenciaDeCalculo> Advertencias);

/// <summary>Totales del documento: se suman por línea y nunca se recalculan sobre el documento.</summary>
public sealed record TotalesDeCalculo(decimal Subtotal, decimal DescuentoTotal, decimal Impuestos, decimal Total);

/// <summary>El cálculo completo. <see cref="FechaOperacion"/> es una sola para todas las líneas. Nunca trae el costo.</summary>
public sealed record CalculoDePrecios(
    DateTimeOffset FechaOperacion, string Moneda, bool PreciosConImpuesto, IReadOnlyList<LineaCalculada> Lineas, TotalesDeCalculo Totales);

/// <summary>
/// Cálculo de precio, descuento e impuestos (SPEC-VEN-001 §5 y §6.1). Lo usan cotizaciones y el presupuesto de otros módulos para que el precio
/// sea el mismo en todos los documentos. Solo lectura: sin transacción propia, sin idempotencia y sin crear solicitudes de autorización
/// (nunca lanza <c>RequiereAutorizacionException</c>). Se puede reintentar sin límite. Errores: <c>core.no_existe</c> (cliente, concepto o cotización de
/// otra empresa), <c>ven.concepto.no_valido</c>, <c>ven.concepto.inactivo</c>, <c>ven.precio.sin_precio</c>, <c>BR-VEN-004</c>.
/// </summary>
public interface ICalculoPrecios
{
    Task<Resultado<CalculoDePrecios>> CalcularAsync(CalcularPreciosPeticion peticion, CancellationToken cancelacion);
}
