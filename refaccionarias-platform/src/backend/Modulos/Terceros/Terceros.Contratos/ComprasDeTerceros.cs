namespace Plataforma.Terceros.Contratos;

/// <summary>De qué empresa y sucursal se piden las compras. Sin sesión: llegan como datos del que llama (la sesión o la sucursal que recorre una tarea programada), nunca de lo que envía el cliente (BR-CORE-001, BR-CORE-002).</summary>
public sealed record AlcanceDeCompras(Guid EmpresaId, Guid SucursalId);

/// <summary>Una compra: un documento de venta confirmado y no cancelado. <c>Fecha</c> es el día local de la sucursal en que se confirmó. Sin líneas, costo ni margen.</summary>
public sealed record CompraDeTercero(Guid DocumentoId, string Folio, DateOnly Fecha, decimal Total, string Moneda);

/// <summary>Total comprado en una moneda; nunca se suman monedas distintas.</summary>
public sealed record TotalPorMoneda(string Moneda, decimal Total);

/// <summary>Las compras de un tercero en un periodo. Un tercero sin compras no aparece en el resultado.</summary>
public sealed record ComprasDeUnTercero(Guid TerceroId, int Compras, IReadOnlyList<TotalPorMoneda> Totales);

/// <summary>Un tercero con compra anterior y ninguna en los últimos N días. <c>Nombre</c> es la copia del que quedó en su última compra.</summary>
public sealed record TerceroSinCompra(Guid TerceroId, string Nombre, CompraDeTercero UltimaCompra);

public sealed record PaginaDeTercerosSinCompra(int Total, IReadOnlyList<TerceroSinCompra> Elementos);

/// <summary>
/// Puerto de compras por tercero (SPEC-CRM-002 §5 y §6.6, SPEC-REP-002 §5.4; T-06). Hermano de <see cref="IDocumentosPorSeguir"/>: vive en TER y CRM lo consume sin conocer al módulo que lo implementa (VEN).
/// «Compra» = documento de venta confirmado y no cancelado, por su fecha de confirmación en el día local de la sucursal; una devolución no la borra. Solo lectura, sin sesión ni transacción propia.
/// </summary>
public interface IComprasDeTerceros
{
    /// <summary>Código del módulo dueño (por ejemplo <c>ven</c>).</summary>
    string Modulo { get; }

    /// <summary>La compra más reciente de cada tercero pedido (por fecha local, luego momento de confirmación e identificador). Quien no compró, o es de otro alcance, no aparece.</summary>
    Task<IReadOnlyDictionary<Guid, CompraDeTercero>> UltimasComprasAsync(AlcanceDeCompras alcance, IReadOnlyCollection<Guid> terceroIds, CancellationToken cancelacion);

    /// <summary>Compras y total por moneda de cada tercero pedido con fechas locales de <paramref name="desde"/> a <paramref name="hasta"/>, ambas incluidas.</summary>
    Task<IReadOnlyDictionary<Guid, ComprasDeUnTercero>> ComprasEnPeriodoAsync(AlcanceDeCompras alcance, IReadOnlyCollection<Guid> terceroIds, DateOnly desde, DateOnly hasta, CancellationToken cancelacion);

    /// <summary>
    /// Terceros con compra anterior y ninguna en los últimos <paramref name="dias"/> días (<paramref name="dias"/> ≥ 1, sin valor por omisión: lo elige quien consulta). Una compra de hace N días ya no cuenta como reciente.
    /// Del más antiguo al más reciente por su última compra y luego por tercero: el orden es estable al paginar. <paramref name="tomar"/> = 0 devuelve solo el total.
    /// Quien nunca compró no aparece aquí: VEN no conoce los roles de TER; el que llama lo completa con sus propios terceros.
    /// </summary>
    Task<PaginaDeTercerosSinCompra> SinCompraAsync(AlcanceDeCompras alcance, DateOnly hoy, int dias, int saltar, int tomar, CancellationToken cancelacion);
}
