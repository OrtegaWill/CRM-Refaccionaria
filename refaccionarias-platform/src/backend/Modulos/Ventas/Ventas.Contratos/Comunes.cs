using System.Text.Json.Serialization;
using Plataforma.Core.Contratos;

namespace Plataforma.Ventas.Contratos;

// Tipos comunes de los contratos en proceso de VEN (SPEC-VEN-001 §6.1). Los importes llevan dos decimales; los precios unitarios, costos y cantidades,
// cuatro; los porcentajes, hasta cuatro (modelo-fisico §2). Las fechas y la moneda las fija el servidor. Nada de aquí es de un giro: el origen de un
// documento viaja como texto opaco <c>modulo.entidad</c>.

/// <summary>Una página de resultados de un contrato en proceso: el total y el renglón de la página pedida.</summary>
public sealed record PaginaDe<T>(int Total, IReadOnlyList<T> Elementos);

/// <summary>Una persona o un tercero con su nombre, tal como lo muestran los documentos.</summary>
public sealed record PersonaNombrada(Guid Id, string Nombre);

/// <summary>El origen opaco de un documento: tipo <c>modulo.entidad</c> e identificador. VEN solo lo guarda (BR-VEN-011).</summary>
public sealed record OrigenDeDocumento(string Tipo, Guid Id);

/// <summary>La unidad de medida copiada a la línea (clave y nombre).</summary>
public sealed record UnidadCopiada(string Clave, string Nombre);

/// <summary>Un impuesto de la línea con su copia (clave, nombre, tasa en porcentaje) y su monto.</summary>
public sealed record ImpuestoCalculado(string Clave, string Nombre, decimal Tasa, decimal Monto);

/// <summary>El descuento elegido de una línea; <see cref="Tipo"/> es <c>ninguno</c> si no hay. Un solo descuento por línea, el mayor (regla dura 7).</summary>
public sealed record DescuentoElegido(string Tipo, decimal Porcentaje, decimal Monto);

/// <summary>Un descuento candidato del paso 2 del cálculo. <see cref="MotivoNoAplicado"/>: <c>noEsElMayor</c>, <c>fueraDeVigencia</c> o <c>sobreTope</c>.</summary>
public sealed record CandidatoDeDescuento(
    string Tipo, decimal Porcentaje, bool Aplicado, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? MotivoNoAplicado);

/// <summary>El disponible de una línea en su almacén (solo con INV habilitado y un concepto que maneja existencias).</summary>
public sealed record ExistenciaDeLinea(Guid AlmacenId, decimal Disponible);

/// <summary>Lo que falta para surtir la línea: <c>cantidad − disponible</c> si es positivo.</summary>
public sealed record FaltanteDeLinea(decimal Cantidad);

/// <summary>Una excepción que la confirmación pedirá autorizar (<c>accion</c> es el permiso de autorizar). Nunca revela el costo.</summary>
public sealed record ExcepcionPorAutorizar(string Accion, decimal ValorSolicitado, UnidadDeValor Unidad, decimal LimiteUsuario);

/// <summary>Un aviso que no detiene el cálculo, por ejemplo <c>ven.precio.cambio_de_lista</c>.</summary>
public sealed record AdvertenciaDeCalculo(string Codigo, string Mensaje);
