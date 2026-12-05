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
