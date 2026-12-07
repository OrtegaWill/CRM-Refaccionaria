namespace Plataforma.Compras.Dominio;

/// <summary>Reglas puras de la cotización de proveedor y su comparación (SPEC-COM-002 §5.2, DN-05): la comparación solo marca, no elige.</summary>
public static class ReglasDeCotizacion
{
    /// <summary>Vencida si su vigencia terminó antes de hoy (fecha local de la sucursal): el mismo día de <c>vigenteHasta</c> todavía vale. Sin vigencia nunca vence.</summary>
    public static bool EstaVencida(DateOnly? vigenteHasta, DateOnly hoy) => vigenteHasta is { } v && v < hoy;

    /// <summary>Una cotización es de comparación si no está descartada ni vencida.</summary>
    public static bool EsComparable(bool descartada, DateOnly? vigenteHasta, DateOnly hoy) => !descartada && !EstaVencida(vigenteHasta, hoy);

    /// <summary>
    /// Marca, entre los renglones de un mismo concepto, los de menor costo y de menor plazo (empates: todos los empatados). Un plazo desconocido (nulo) nunca se marca;
    /// si ninguno tiene plazo, ninguno se marca. Devuelve una marca por renglón, en el mismo orden.
    /// </summary>
    public static IReadOnlyList<(bool MenorCosto, bool MenorPlazo)> Marcar(IReadOnlyList<(decimal Costo, int? Plazo)> renglones)
    {
        ArgumentNullException.ThrowIfNull(renglones);
        if (renglones.Count == 0)
        {
            return [];
        }

        var menorCosto = renglones.Min(r => r.Costo);
        var conPlazo = renglones.Where(r => r.Plazo is not null).ToList();
        int? menorPlazo = conPlazo.Count == 0 ? null : conPlazo.Min(r => r.Plazo!.Value);
        return [.. renglones.Select(r => (r.Costo == menorCosto, menorPlazo is { } p && r.Plazo == p))];
    }
}
