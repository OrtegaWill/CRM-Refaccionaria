using System.Text.Json.Serialization;
using Plataforma.Compartido;

namespace Plataforma.Ventas.Contratos;

/// <summary>Una línea a calcular. Con <see cref="PrecioManual"/> la línea no recibe descuento alguno (SPEC-VEN-001 duda N6); no puede traer los dos a la vez (BR-VEN-004).</summary>
public sealed record LineaACalcular(
    Guid? LineaId, Guid ConceptoId, decimal Cantidad, Guid? AlmacenId, decimal? PrecioManual, decimal? DescuentoManual, Guid? CotizacionLineaId);

/// <summary>Cuerpo de «Calcular». Sin <see cref="ClienteId"/> se usa el cliente «público en general» de la empresa (BR-TER-005). <see cref="IncluirExistencia"/> vale verdadero por omisión si INV está habilitado.</summary>
public sealed record CalcularPreciosPeticion(Guid? ClienteId, Guid? CotizacionId, IReadOnlyList<LineaACalcular> Lineas, bool? IncluirExistencia);

/// <summary>Una línea calculada. <see cref="OrigenPrecio"/> dice de dónde salió <see cref="PrecioLista"/>: <c>empresa</c>, <c>sucursal</c> o nulo (SPEC-CAT-002 §5; IT-603). <c>existencia</c> y <c>faltante</c> se omiten cuando no aplican (no viajan en <c>null</c>). <see cref="Importe"/> es lo que paga el cliente por ella; <c>Base + Σ impuestos = Importe</c> siempre (BR-CAT-006, BR-CAT-007).</summary>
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
    string? OrigenPrecio,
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

/// <summary>
/// Cálculo de precio, descuento e impuestos para un documento de otro módulo (SPEC-TAL-002 §6.1 punto 3, IT-085). Es el mismo cálculo de la venta, publicado: quien llama
/// no suma, no redondea ni aplica impuestos o descuentos. Solo lectura, sin transacción propia ni idempotencia; nunca lanza <c>RequiereAutorizacionException</c>: las excepciones
/// de las líneas de lista viajan en <c>RequiereAutorizacion</c>. Los errores de VEN suben tal cual (<c>core.no_existe</c>, <c>ven.precio.sin_precio</c>, <c>ven.concepto.inactivo</c>,
/// <c>BR-VEN-004</c>, <c>core.datos_invalidos</c>) y, con precio convenido en un concepto que maneja existencias, <c>ven.calculo.precio_convenido_no_valido</c>.
/// </summary>
public interface ICalculoPorOrigen
{
    Task<Resultado<CalculoDePrecios>> CalcularAsync(CalcularPorOrigenPeticion peticion, CancellationToken cancelacion);
}

/// <summary>Cuerpo del cálculo por origen. El cliente es obligatorio; <see cref="IncluirExistencia"/> agrega el disponible (informativo) de las líneas con existencias.</summary>
public sealed record CalcularPorOrigenPeticion(Guid ClienteId, IReadOnlyList<LineaPorCalcularDeOrigen> Lineas, bool IncluirExistencia);

/// <summary>
/// Una línea en exactamente una forma: de lista (con <see cref="DescuentoManual"/> opcional), con <see cref="PrecioConvenido"/> (sustituye al de lista, excluye descuentos, no pide
/// permiso ni autorización de precio: de su política responde quien llama; no exige precio de lista vigente; solo conceptos sin existencias) o con <see cref="Firme"/>.
/// </summary>
public sealed record LineaPorCalcularDeOrigen(
    Guid LineaId, Guid ConceptoId, decimal Cantidad, Guid? AlmacenId, decimal? DescuentoManual, decimal? PrecioConvenido, CopiaFirme? Firme);

/// <summary>
/// Lo ya decidido y guardado: se recalcula la cantidad con esto, aunque el catálogo haya cambiado. Sin excepciones ni consulta de precios.
/// <para><see cref="DescuentoTipo"/> es «ninguno», «cliente», «producto», «categoria», «volumen», «promocion» o «manual»; otro valor, o un impuesto nulo o sin clave o nombre, es
/// <c>core.datos_invalidos</c>. En el documento por origen, una línea con copia firme ignora su <c>PrecioAplicado</c> y su <c>Descuento</c> en el cálculo (solo cuentan para la huella).</para>
/// <para><see cref="OrigenPrecio"/> es el origen guardado de <see cref="PrecioLista"/> (<c>empresa</c>, <c>sucursal</c> o nulo; SPEC-CAT-002 §5; IT-619): VEN lo copia tal cual a la línea calculada y al
/// documento, nunca lo vuelve a resolver. No cambia ningún importe.</para>
/// </summary>
public sealed record CopiaFirme(
    Guid ListaPrecioId, decimal PrecioLista, decimal? PrecioConvenido, string DescuentoTipo, decimal DescuentoPorcentaje,
    bool PreciosConImpuesto, IReadOnlyList<ImpuestoFirme> Impuestos, string? OrigenPrecio = null);

/// <summary>Un impuesto copiado, con su tasa en porcentaje.</summary>
public sealed record ImpuestoFirme(string Clave, string Nombre, decimal Tasa);
