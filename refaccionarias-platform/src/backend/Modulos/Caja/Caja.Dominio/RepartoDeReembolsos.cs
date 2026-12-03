namespace Plataforma.Caja.Dominio;

/// <summary>Un pago original con lo que aún se le puede devolver (<c>importe - cambio - lo ya reembolsado</c>), en el orden en que se cobró.</summary>
public sealed record PagoReembolsable(Guid PagoId, decimal Reembolsable);

/// <summary>
/// A qué pagos se devuelve un importe (SPEC-VEN-003 §5.1, dudas N5 y N6): en el orden en que se cobraron, cada uno hasta lo que pagó y en su misma forma. Función pura.
/// </summary>
public static class RepartoDeReembolsos
{
    /// <summary>
    /// Lo que corresponde devolver a cada pago para sumar <paramref name="total"/>: el primero cobrado, hasta su tope; luego el siguiente. Nulo si los pagos no alcanzan
    /// (devolver más de lo pagado). Los pagos sin nada que devolver no aparecen.
    /// </summary>
    public static IReadOnlyList<(Guid PagoId, decimal Importe)>? Esperado(IReadOnlyList<PagoReembolsable> enOrdenDeCobro, decimal total)
    {
        ArgumentNullException.ThrowIfNull(enOrdenDeCobro);
        var resto = total;
        var resultado = new List<(Guid, decimal)>();
        foreach (var p in enOrdenDeCobro)
        {
            if (resto <= 0m)
            {
                break;
            }

            var parte = Math.Min(resto, Math.Max(0m, p.Reembolsable));
            if (parte > 0m)
            {
                resultado.Add((p.PagoId, parte));
                resto -= parte;
            }
        }

        return resto > 0m ? null : resultado;
    }
}
