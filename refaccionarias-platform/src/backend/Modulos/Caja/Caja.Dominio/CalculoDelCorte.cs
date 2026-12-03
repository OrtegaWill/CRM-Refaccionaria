namespace Plataforma.Caja.Dominio;

/// <summary>Lo cobrado en una forma de pago durante el turno: suma de lo entregado y del cambio devuelto. Los reembolsos son importes negativos (SPEC-POS-001 §5.1).</summary>
public sealed record PagosDeForma(string FormaPagoId, decimal Importe, decimal Cambio);

/// <summary>Suma de los movimientos de caja del turno por tipo.</summary>
public sealed record MovimientosDelTurno(decimal Entradas, decimal Salidas, decimal Retiros)
{
    public static MovimientosDelTurno Ninguno { get; } = new(0m, 0m, 0m);
}

/// <summary>Lo declarado, lo esperado y su diferencia de una forma de pago (negativa es faltante).</summary>
public sealed record RenglonDeCorte(string FormaPagoId, decimal Declarado, decimal Esperado, decimal Diferencia);

/// <summary>
/// Efectivo esperado y diferencia (SPEC-POS-001 §5.1, §6.4). Reglas puras, sin acceso a datos:
/// efectivo = fondo + Σ efectivo recibido − Σ cambio − Σ devoluciones en efectivo + Σ entradas − Σ salidas − Σ retiros; otra forma = Σ pagos − Σ devoluciones.
/// </summary>
public static class CalculoDelCorte
{
    /// <summary>El esperado de cada forma. La forma de efectivo siempre aparece, aunque no haya cobros, porque lleva el fondo y los movimientos.</summary>
    public static IReadOnlyDictionary<string, decimal> Esperado(decimal fondo, string? claveDeEfectivo, IEnumerable<PagosDeForma> pagos, MovimientosDelTurno movimientos)
    {
        ArgumentNullException.ThrowIfNull(pagos);
        ArgumentNullException.ThrowIfNull(movimientos);
        var esperado = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var p in pagos)
        {
            // importe positivo = cobro; negativo = devolución; el cambio sale de lo recibido, nunca de otra forma.
            esperado[p.FormaPagoId] = esperado.GetValueOrDefault(p.FormaPagoId) + p.Importe - p.Cambio;
        }

        if (claveDeEfectivo is not null)
        {
            esperado[claveDeEfectivo] = esperado.GetValueOrDefault(claveDeEfectivo) + fondo + movimientos.Entradas - movimientos.Salidas - movimientos.Retiros;
        }

        return esperado;
    }

    /// <summary>El efectivo disponible para un retiro o una salida: el esperado de la forma de efectivo.</summary>
    public static decimal EfectivoEsperado(decimal fondo, string? claveDeEfectivo, IEnumerable<PagosDeForma> pagos, MovimientosDelTurno movimientos) =>
        claveDeEfectivo is null ? 0m : Esperado(fondo, claveDeEfectivo, pagos, movimientos).GetValueOrDefault(claveDeEfectivo);

    /// <summary>Un renglón por forma que tenga esperado o declarado; lo no declarado se toma como cero.</summary>
    public static IReadOnlyList<RenglonDeCorte> Renglones(IReadOnlyDictionary<string, decimal> esperado, IReadOnlyDictionary<string, decimal> declarado)
    {
        ArgumentNullException.ThrowIfNull(esperado);
        ArgumentNullException.ThrowIfNull(declarado);
        return
        [
            .. esperado.Keys.Union(declarado.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(forma =>
            {
                var d = declarado.GetValueOrDefault(forma);
                var e = esperado.GetValueOrDefault(forma);
                return new RenglonDeCorte(forma, d, e, d - e);
            }),
        ];
    }

    /// <summary>
    /// Suma del valor absoluto de las diferencias que pasan de la tolerancia, por forma de pago: una forma fuera basta aunque otra compense (SPEC-POS-001 §5.1).
    /// Con tolerancia sin definir vale 0: toda diferencia distinta de cero está fuera (criterio 5).
    /// </summary>
    public static decimal FueraDeTolerancia(IEnumerable<RenglonDeCorte> renglones, decimal? tolerancia)
    {
        ArgumentNullException.ThrowIfNull(renglones);
        var tope = tolerancia ?? 0m;
        return renglones.Where(r => Math.Abs(r.Diferencia) > tope).Sum(r => Math.Abs(r.Diferencia));
    }
}
