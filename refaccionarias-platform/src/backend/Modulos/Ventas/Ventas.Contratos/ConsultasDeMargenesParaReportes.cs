namespace Plataforma.Ventas.Contratos;

// Márgenes y opciones de filtro de SPEC-REP-001 §2.5 y §6.1 (IT-056 parte 3). Con AlcanceDeReporte.ConCosto en falso VEN no lee ni devuelve costos: los campos de costo van nulos y ningún orden o filtro
// puede depender de ellos. El costo es el de la salida, copiado en la línea al vender (BR-INV-008): un cambio posterior no lo revalúa.

/// <summary>Agrupaciones de <c>margenes</c>.</summary>
public enum AgrupacionDeMargenes
{
    Producto,
    Marca,
    Categoria,
}

public sealed record FiltroDeMargenes(AgrupacionDeMargenes Agrupar, Guid? VendedorId, string? Marca, string? Categoria);

/// <summary>
/// Una fila de <c>margenes</c>. <see cref="Grupo"/> es el nombre del grupo; <see cref="GrupoId"/>, el producto. <see cref="VentaSinCosto"/>, <see cref="Costo"/> y <see cref="Margen"/> son nulos con
/// <c>ConCosto: false</c>. <see cref="CantidadNeta"/> solo con la agrupación por producto.
/// </summary>
public sealed record FilaDeMargenes(Guid? GrupoId, string Grupo, decimal? CantidadNeta, decimal VentaSinImpuesto, decimal? VentaSinCosto, decimal? Costo, decimal? Margen, decimal? MargenPorcentaje);

/// <summary><see cref="Redondeo"/>: venta sin impuesto de los documentos − Σ de las filas (solo sin filtro de línea).</summary>
public sealed record TotalesDeMargenes(decimal VentaSinImpuesto, decimal? VentaSinCosto, decimal? Costo, decimal? Margen, decimal? MargenPorcentaje, decimal? Redondeo);

public sealed record FiltroDeBajoMargen(Guid? VendedorId, Guid? AutorizadorId);

public sealed record FilaDeBajoMargen(
    Guid DocumentoId, Guid LineaId, DateTimeOffset Fecha, string Folio, Guid ClienteId, string Cliente, Guid VendedorId, string Codigo, string Descripcion, decimal Cantidad, decimal PrecioSinImpuesto,
    decimal VentaSinImpuesto, decimal? CostoUnitario, decimal? Costo, decimal? Margen, decimal? MargenPorcentaje, Guid AutorizadorId, bool Cancelada);

public sealed record TotalesDeBajoMargen(long Lineas, decimal VentaSinImpuesto, decimal? Costo, decimal? Margen);

/// <summary>
/// Una opción de un filtro: una persona (<see cref="Id"/>) o un texto (marca o categoría, <see cref="Texto"/>). REP resuelve los nombres de personas.
/// </summary>
public sealed record OpcionDeVentas(Guid? Id, string? Texto);
