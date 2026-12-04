using Plataforma.Core.Contratos;

namespace Plataforma.Ventas.Contratos;

// Contrato de lectura que VEN publica para REP (SPEC-REP-001 §5 y §6.1 punto 5). Las fórmulas son las de §2.1: la venta cuenta en la fecha de su documento, la cancelación
// y la devolución restan en su propia fecha, atribuidas al vendedor y al turno del documento original. El alcance llega como dato: VEN no lee la sesión. Con
// AlcanceDeReporte.ConCosto en falso VEN no lee ni devuelve costos (no hay método de costo en este contrato en la parte 1).

/// <summary>Agrupaciones del reporte <c>ventas</c>. VEN no conoce cajas: <see cref="Turno"/> devuelve el turno y REP lo cruza con la caja.</summary>
public enum AgrupacionDeVentas
{
    Dia,
    Turno,
    Vendedor,
    Producto,
    Marca,
    Categoria,
}

/// <summary>
/// Filtros de las consultas de ventas. <see cref="TurnoIds"/> es el filtro por caja ya resuelto por REP; Marca y categoría son las copiadas en la línea.
/// </summary>
public sealed record FiltroDeVentas(
    AgrupacionDeVentas Agrupar,
    Guid? VendedorId = null,
    IReadOnlyList<Guid>? TurnoIds = null,
    Guid? ClienteId = null,
    Guid? ConceptoId = null,
    string? Marca = null,
    string? Categoria = null)
{
    /// <summary>Con un filtro de producto, marca o categoría todo se calcula por línea (§2.2).</summary>
    public bool PorLinea => ConceptoId is not null || Marca is not null || Categoria is not null || Agrupar is AgrupacionDeVentas.Producto or AgrupacionDeVentas.Marca or AgrupacionDeVentas.Categoria;
}

/// <summary>Una fila de <c>ventas</c>: la clave del grupo y los importes ya a centavos. <c>Dia</c> viene solo con <see cref="AgrupacionDeVentas.Dia"/>.</summary>
public sealed record FilaDeVentas(Guid? GrupoId, string? Grupo, DateOnly? Dia, long Documentos, decimal VentaBruta, decimal Cancelado, decimal Devuelto, decimal VentaNeta, decimal Impuestos, decimal VentaNetaSinImpuesto);

/// <summary>Totales de todo el filtro. <see cref="Redondeo"/> = total de los documentos − Σ de las filas (solo por línea y sin filtro de línea; en los demás, cero).</summary>
public sealed record TotalesDeVentas(long Documentos, decimal VentaBruta, decimal Cancelado, decimal Devuelto, decimal VentaNeta, decimal Impuestos, decimal VentaNetaSinImpuesto, decimal Redondeo);

public sealed record FilaDeVendedor(Guid VendedorId, long Documentos, decimal VentaBruta, decimal Cancelado, decimal Devuelto, decimal VentaNeta, decimal Descuento, decimal? DescuentoPromedio, long Devoluciones, decimal? PorcentajeDevuelto);

public sealed record TotalesDeVendedores(long Documentos, decimal VentaBruta, decimal Cancelado, decimal Devuelto, decimal VentaNeta, decimal Descuento, decimal? DescuentoPromedio, long Devoluciones, decimal? PorcentajeDevuelto);

public sealed record FilaDeDescuento(string Tipo, long Lineas, decimal Otorgado, decimal Cancelado, decimal Neto);

public sealed record TotalesDeDescuentos(long Lineas, decimal Otorgado, decimal Cancelado, decimal Neto, decimal Redondeo);

public sealed record FiltroDeDescuentosAutorizados(Guid? VendedorId, Guid? AutorizadorId, string? Excepcion);

public sealed record FilaDeDescuentoAutorizado(
    Guid DocumentoId, Guid LineaId, DateTimeOffset Fecha, string Folio, Guid ClienteId, string Cliente, Guid VendedorId, string Codigo, string Descripcion, decimal Cantidad, string Excepcion,
    decimal PrecioLista, decimal PrecioAplicado, decimal DescuentoPorcentaje, decimal DescuentoMonto, Guid AutorizadorId, bool Heredada, bool Cancelada);

public sealed record TotalesDeDescuentosAutorizados(long Lineas, decimal DescuentoMonto);

/// <summary><c>Tipo</c> es <c>cancelacion</c> o <c>devolucion</c>.</summary>
public sealed record FiltroDeCorrecciones(string? Tipo, Guid? VendedorId, Guid? MotivoId, Guid? AutorizadorId);

public sealed record FilaDeCorreccion(
    Guid Id, Guid DocumentoId, DateTimeOffset Fecha, string Tipo, string? Folio, string FolioVenta, DateTimeOffset FechaVenta, Guid ClienteId, string Cliente, Guid VendedorId,
    decimal Importe, decimal Reembolsado, decimal ASaldoFavor, decimal SinDinero, string? Motivo, Guid? AutorizadorId, Guid? AutorizadorPlazoId, DateTimeOffset Registro);

public sealed record TotalesDeCorrecciones(long Cancelaciones, decimal ImporteCancelaciones, long Devoluciones, decimal ImporteDevoluciones, decimal Importe, decimal Reembolsado, decimal ASaldoFavor, decimal SinDinero);

public sealed record FiltroDeMasVendidos(string Por, string? Marca, string? Categoria, string? TipoConcepto);

public sealed record FilaDeMasVendido(Guid ConceptoId, string Codigo, string Descripcion, string Marca, string Categoria, string Unidad, decimal CantidadNeta, decimal VentaNeta, long Documentos);

public sealed record TotalesDeMasVendidos(decimal VentaNeta, long Documentos);

/// <summary>Consultas de ventas para reportes. Cada una corre en la transacción de lectura que REP abrió y devuelve las filas pedidas y los totales de todo el filtro.</summary>
public interface IConsultasVentas
{
    Task<FilasDeReporte<FilaDeVentas, TotalesDeVentas>> VentasAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeVentas filtro, PaginaDeReporte pagina, CancellationToken cancelacion);

    Task<FilasDeReporte<FilaDeVendedor, TotalesDeVendedores>> VendedoresAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, Guid? vendedorId, PaginaDeReporte pagina, CancellationToken cancelacion);

    Task<FilasDeReporte<FilaDeDescuento, TotalesDeDescuentos>> DescuentosAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, Guid? vendedorId, PaginaDeReporte pagina, CancellationToken cancelacion);

    Task<FilasDeReporte<FilaDeDescuentoAutorizado, TotalesDeDescuentosAutorizados>> DescuentosAutorizadosAsync(
        AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeDescuentosAutorizados filtro, PaginaDeReporte pagina, CancellationToken cancelacion);

    Task<FilasDeReporte<FilaDeCorreccion, TotalesDeCorrecciones>> CorreccionesAsync(
        AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeCorrecciones filtro, PaginaDeReporte pagina, CancellationToken cancelacion);

    Task<FilasDeReporte<FilaDeMasVendido, TotalesDeMasVendidos>> MasVendidosAsync(
        AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeMasVendidos filtro, PaginaDeReporte pagina, CancellationToken cancelacion);

    Task<FilasDeReporte<FilaDeMargenes, TotalesDeMargenes>> MargenesAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeMargenes filtro, PaginaDeReporte pagina, CancellationToken cancelacion);

    Task<FilasDeReporte<FilaDeBajoMargen, TotalesDeBajoMargen>> BajoMargenAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeBajoMargen filtro, PaginaDeReporte pagina, CancellationToken cancelacion);

    /// <summary>
    /// Quién o qué aparece en <paramref name="reporte"/> en el periodo, para el <paramref name="filtro"/> (<c>vendedorId</c>, <c>autorizadorId</c>, <c>marca</c> o <c>categoria</c>), con el alcance dado.
    /// Con alcance propio, solo lo de esa persona. <paramref name="busqueda"/> solo se aplica a marca y categoría; REP busca por nombre en las personas.
    /// </summary>
    Task<IReadOnlyList<OpcionDeVentas>> OpcionesAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, string reporte, string filtro, string? busqueda, CancellationToken cancelacion);

    /// <summary>
    /// Opciones con identificador y nombre (<c>Texto</c>): con <c>clienteId</c>, los clientes de las ventas, cancelaciones y devoluciones del periodo, con el nombre copiado en su documento más reciente; con
    /// <c>motivoId</c>, los motivos de las cancelaciones y devoluciones del periodo. Otro filtro no devuelve nada. Con alcance propio, solo lo de los documentos de esa persona.
    /// </summary>
    Task<IReadOnlyList<OpcionDeVentas>> OpcionesConNombreAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, string filtro, CancellationToken cancelacion);
}
