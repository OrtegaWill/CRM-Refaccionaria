namespace Plataforma.Caja.Dominio;

/// <summary>
/// Un pago original con lo que aún se le puede devolver (<c>importe - cambio - lo ya reembolsado</c>). <see cref="Cobro"/> es el momento del cobro: los pagos de un mismo cobro (misma
/// venta, mismo instante) no tienen orden entre sí; solo lo tienen los cobros.
/// </summary>
public sealed record PagoReembolsable(Guid PagoId, decimal Reembolsable, DateTime Cobro);

/// <summary>
/// A qué pagos se devuelve un importe (SPEC-VEN-003 §5.1, dudas N5 y N6): en el orden en que se cobraron, cada uno hasta lo que pagó y en su misma forma. Función pura.
/// </summary>
public static class RepartoDeReembolsos
{
    /// <summary>
    /// Lo que corresponde devolver a cada pago para sumar <paramref name="total"/>: el primero cobrado, hasta su tope; luego el siguiente. Nulo si los pagos no alcanzan
    /// (devolver más de lo pagado). Los pagos sin nada que devolver no aparecen.
    /// </summary>
    public static IReadOnlyList<(DateTime Cobro, decimal Importe)>? Esperado(IReadOnlyList<PagoReembolsable> pagos, decimal total)
    {
        ArgumentNullException.ThrowIfNull(pagos);
        var resto = total;
        var resultado = new List<(DateTime, decimal)>();
        foreach (var cobro in pagos.GroupBy(p => p.Cobro).OrderBy(g => g.Key))
        {
            if (resto <= 0m)
            {
                break;
            }

            var parte = Math.Min(resto, cobro.Sum(p => Math.Max(0m, p.Reembolsable)));
            if (parte > 0m)
            {
                resultado.Add((cobro.Key, parte));
                resto -= parte;
            }
        }

        return resto > 0m ? null : resultado;
    }
}
