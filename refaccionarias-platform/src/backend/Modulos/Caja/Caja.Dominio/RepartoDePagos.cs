namespace Plataforma.Caja.Dominio;

/// <summary>Un pago ya validado contra el catálogo de formas de pago: <see cref="Importe"/> es lo que la persona entrega.</summary>
public sealed record PagoPorCobrar(Guid PagoId, string FormaPagoId, decimal Importe, string? Referencia, bool EsEfectivo);

/// <summary>Un pago con su parte de cambio. Lo aplicado al documento es <see cref="Aplicado"/> (<c>importe − cambio</c>).</summary>
public sealed record PagoRepartido(PagoPorCobrar Pago, decimal Cambio)
{
    public decimal Aplicado => Pago.Importe - Cambio;
}

/// <summary>
/// Reparto del cambio entre los pagos de un cobro (SPEC-POS-001 §5.1, «Cobro y cambio»). <b>El cambio solo sale del efectivo</b>: se asigna al renglón de efectivo y no puede
/// ser mayor que lo recibido en efectivo; un pago electrónico o de otro tipo nunca genera cambio. Reglas puras, sin acceso a datos.
/// </summary>
public static class RepartoDePagos
{
    /// <summary>Lo que se entrega de más sobre lo que el documento puede recibir, a centavos.</summary>
    public static decimal CambioDe(IEnumerable<PagoPorCobrar> pagos, decimal aplicable)
    {
        ArgumentNullException.ThrowIfNull(pagos);
        return Math.Max(0m, pagos.Sum(p => p.Importe) - aplicable);
    }

    /// <returns>El reparto, o nulo si el cambio es mayor que el efectivo recibido (no hay de dónde darlo).</returns>
    public static IReadOnlyList<PagoRepartido>? Repartir(IReadOnlyList<PagoPorCobrar> pagos, decimal cambio)
    {
        ArgumentNullException.ThrowIfNull(pagos);
        var efectivo = pagos.Where(p => p.EsEfectivo).Sum(p => p.Importe);
        if (cambio < 0m || cambio > efectivo)
        {
            return null;
        }

        var reparto = new List<PagoRepartido>(pagos.Count);
        var porDar = cambio;
        foreach (var p in pagos)
        {
            var de = p.EsEfectivo ? Math.Min(porDar, p.Importe) : 0m;
            porDar -= de;
            reparto.Add(new PagoRepartido(p, de));
        }

        return reparto;
    }

    /// <summary>Verdadero si el texto parece un número de tarjeta: de 13 a 19 dígitos (con espacios o guiones) que pasan la verificación de Luhn (SPEC-POS-001 duda T6).</summary>
    public static bool PareceNumeroDeTarjeta(string? referencia)
    {
        if (string.IsNullOrWhiteSpace(referencia))
        {
            return false;
        }

        var digitos = new List<int>();
        foreach (var c in referencia)
        {
            if (c is ' ' or '-')
            {
                continue;
            }

            if (c is < '0' or > '9')
            {
                return false;
            }

            digitos.Add(c - '0');
        }

        if (digitos.Count is < 13 or > 19)
        {
            return false;
        }

        var suma = 0;
        var doble = false;
        for (var i = digitos.Count - 1; i >= 0; i--)
        {
            var d = digitos[i];
            if (doble)
            {
                d *= 2;
                if (d > 9)
                {
                    d -= 9;
                }
            }

            suma += d;
            doble = !doble;
        }

        return suma % 10 == 0;
    }
}
