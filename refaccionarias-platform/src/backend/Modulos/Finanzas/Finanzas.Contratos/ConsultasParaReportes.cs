using Plataforma.Core.Contratos;

namespace Plataforma.Finanzas.Contratos;

// Contrato de lectura que FIN publica para REP (SPEC-REP-001 §2.4): cartera al momento por cliente. Límite y saldo a favor son de la empresa y no se restan del saldo. El saldo incluye los saldos iniciales y dice cuánto es de ellos (SPEC-FIN-001 T-SI-4).

public sealed record FiltroDeCartera(Guid? ClienteId, bool SoloVencidos);

public sealed record FilaDeCartera(Guid ClienteId, string Cliente, long Documentos, decimal Saldo, decimal PorVencer, decimal Vencido, int DiasMaximo, decimal? Limite, decimal SaldoAFavor, decimal SaldoDeSaldosIniciales = 0m);

public interface IConsultasCartera
{
    /// <summary>Un cliente por fila, solo con adeudo (saldo mayor que cero). <paramref name="hoy"/> es la fecha local de la sucursal. REP ordena y pagina.</summary>
    Task<IReadOnlyList<FilaDeCartera>> CarteraAsync(AlcanceDeReporte alcance, DateOnly hoy, FiltroDeCartera filtro, CancellationToken cancelacion);
}

// Contrato de lectura que FIN publica para REP (SPEC-REP-002 §5.1 y §6.2): por pagar por proveedor y antigüedad de saldos por pagar o por cobrar. Interfaz aparte de IConsultasCartera (decisión del coordinador, T4).
// Solo MXN (DEC-116). Los rangos de antigüedad los trae REP como parámetro (DN-R-02, pendiente de dato): sin rangos, la consulta recibe una lista vacía y no inventa ninguno.

public static class TiposDeAntiguedad
{
    public const string Pagar = "pagar";
    public const string Cobrar = "cobrar";
}

/// <summary>Filtro de <see cref="IConsultasPorPagar.PorPagarAsync"/>.</summary>
public sealed record FiltroDeProveedoresPorPagar(Guid? ProveedorId, bool SoloVencidos);

/// <summary>Un proveedor por fila, solo con adeudo. El saldo a favor del proveedor va aparte y no se resta del saldo.</summary>
public sealed record FilaDePorPagar(Guid ProveedorId, string Proveedor, long Documentos, decimal Saldo, decimal PorVencer, decimal Vencido, int DiasMaximo, decimal SaldoAFavor);

/// <summary>Rango de días de vencido, ambos extremos incluidos; <see cref="Hasta"/> nulo es abierto. <see cref="Desde"/> es 1 o más (cero días de vencido es «por vencer»).</summary>
public sealed record RangoDeAntiguedad(int Desde, int? Hasta);

/// <summary>
/// Un proveedor o cliente por fila. <see cref="PorVencer"/>: vence en la fecha de corte o después. <see cref="PorRango"/>: un importe por cada rango recibido, en su orden. <see cref="FueraDeRango"/>: vencido que no cae en ningún rango.
/// Saldo = PorVencer + Σ PorRango + FueraDeRango.
/// </summary>
public sealed record FilaDeAntiguedad(Guid TerceroId, string Tercero, decimal Saldo, decimal PorVencer, IReadOnlyList<decimal> PorRango, decimal FueraDeRango);

public interface IConsultasPorPagar
{
    /// <summary>Un proveedor por fila, con saldo mayor que cero en documentos abiertos. <paramref name="hoy"/> es la fecha local de la sucursal. REP ordena y pagina.</summary>
    Task<IReadOnlyList<FilaDePorPagar>> PorPagarAsync(AlcanceDeReporte alcance, DateOnly hoy, FiltroDeProveedoresPorPagar filtro, CancellationToken cancelacion);

    /// <summary>
    /// Antigüedad por <paramref name="tipo"/> (<see cref="TiposDeAntiguedad"/>). Los días de vencido son <c>corte - vence</c>; solo entran documentos con saldo mayor que cero y fecha de documento hasta el corte. Los rangos no deben traslaparse.
    /// Tipo desconocido o rangos inválidos lanzan <see cref="ArgumentException"/>.
    /// </summary>
    Task<IReadOnlyList<FilaDeAntiguedad>> AntiguedadAsync(AlcanceDeReporte alcance, DateOnly corte, IReadOnlyList<RangoDeAntiguedad> rangos, string tipo, CancellationToken cancelacion);
}
