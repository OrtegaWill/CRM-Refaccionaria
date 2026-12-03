using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Contratos;

// Contrato de lectura que POS publica para REP (SPEC-REP-001 §2.4 y §5). El alcance llega como dato: POS no lee la sesión. Corte a ciegas (DEC-153, DEC-157): ninguna consulta calcula el esperado en
// vivo de un turno abierto; un turno abierto (o reabierto: su corte anterior está anulado) aparece sin esperado, declarado ni diferencia, y los pagos de turnos abiertos solo salen con IncluirTurnosAbiertos.

public sealed record FiltroDeCortes(Guid? CajaId, Guid? CajeroId, bool SoloConDiferencia);

public sealed record FormaDeCorte(string Forma, decimal Declarado, decimal? Esperado, decimal? Diferencia);

public sealed record FilaDeCorte(
    Guid TurnoId, Guid CajaId, string Caja, Guid CajeroId, string Estado, DateTimeOffset AbiertoEn, DateTimeOffset? CerradoEn, decimal FondoInicial, decimal? Esperado, decimal? Declarado, decimal? Diferencia,
    decimal? Tolerancia, Guid? AutorizacionId, Guid? CortadoPorId, string? Motivo, int Declaraciones, int Reaperturas, IReadOnlyList<FormaDeCorte> Formas);

/// <summary><c>Faltantes</c> y <c>Sobrantes</c> son magnitudes positivas de las diferencias por turno; <c>Diferencia</c> = Sobrantes − Faltantes.</summary>
public sealed record TotalesDeCortes(int Turnos, int TurnosAbiertos, decimal Esperado, decimal Declarado, decimal Diferencia, decimal Faltantes, decimal Sobrantes);

public enum AgrupacionDeCobros
{
    FormaPago,
    Dia,
    Caja,
    Cajero,
    Turno,
}

/// <summary><see cref="PagadoTipo"/> filtra por tipo de lo pagado (<c>ven.documento</c>, <c>fin.abono</c>). Sin <see cref="IncluirTurnosAbiertos"/> los pagos de turnos abiertos se excluyen y se cuentan.</summary>
public sealed record FiltroDeCobros(AgrupacionDeCobros Agrupar, string? FormaPagoId, Guid? CajaId, Guid? CajeroId, bool IncluirTurnosAbiertos, string? PagadoTipo = null);

/// <summary>Una fila de <c>cobros</c>. Según la agrupación vienen <c>Clave</c> (forma), <c>GrupoId</c> (caja, cajero o turno), <c>Grupo</c> (texto) o <c>Dia</c>; en turno, <c>AbiertoEn</c>.</summary>
public sealed record FilaDeCobro(
    string? Clave, Guid? GrupoId, string? Grupo, DateOnly? Dia, DateTimeOffset? AbiertoEn, long Operaciones, decimal Cobrado, decimal Devuelto, decimal Neto, decimal DeVentas, decimal DeAbonos, decimal CambioEntregado);

public sealed record TotalesDeCobros(long Operaciones, decimal Cobrado, decimal Devuelto, decimal Neto, decimal DeVentas, decimal DeAbonos, decimal CambioEntregado, int TurnosAbiertosExcluidos);

public sealed record TurnoParaReporte(Guid TurnoId, Guid CajaId, string CajaNombre, Guid CajeroId, bool Abierto);

/// <summary>Una opción de filtro de POS: el identificador de la caja o de la persona que abrió turno y, si es caja, su nombre.</summary>
public sealed record OpcionDeCaja(Guid Id, string? Texto);

public interface IConsultasCaja
{
    /// <summary>Cajas (<c>cajaId</c>) o cajeros (<c>cajeroId</c>) con turno abierto en el periodo, dentro del alcance; con alcance propio, solo los turnos de esa persona.</summary>
    Task<IReadOnlyList<OpcionDeCaja>> OpcionesAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, string filtro, CancellationToken cancelacion);

    Task<FilasDeReporte<FilaDeCorte, TotalesDeCortes>> CortesAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeCortes filtro, PaginaDeReporte pagina, CancellationToken cancelacion);

    /// <summary>Todas las filas del filtro y sus totales; REP las ordena y pagina (el grupo se completa con nombres de otros módulos).</summary>
    Task<(IReadOnlyList<FilaDeCobro> Filas, TotalesDeCobros Totales)> CobrosAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeCobros filtro, CancellationToken cancelacion);

    Task<IReadOnlyList<TurnoParaReporte>> TurnosAsync(AlcanceDeReporte alcance, IReadOnlyCollection<Guid> turnoIds, CancellationToken cancelacion);

    /// <summary>Todos los turnos de la caja (para filtrar ventas por caja: una corrección pertenece al turno del documento original, aunque sea de otro día).</summary>
    Task<IReadOnlyList<Guid>> TurnosDeCajaAsync(AlcanceDeReporte alcance, Guid cajaId, CancellationToken cancelacion);

    /// <summary>Cuántos turnos abiertos (o reabiertos) hay con apertura en el periodo.</summary>
    Task<int> TurnosAbiertosAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, CancellationToken cancelacion);
}
