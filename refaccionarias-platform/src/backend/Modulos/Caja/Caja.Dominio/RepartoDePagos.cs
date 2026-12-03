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

    /// <summary>
    /// Verdadero si el texto lleva, en cualquier parte, algo que parece un número de tarjeta: de 13 a 19 dígitos que pasan la verificación de Luhn, juntos o separados por
    /// espacios, guiones, puntos u otro signo (SPEC-POS-001 duda T6). Las letras cortan la cadena; un folio de más de 19 dígitos seguidos no es una tarjeta.
    /// </summary>
    public static bool PareceNumeroDeTarjeta(string? referencia)
    {
        if (string.IsNullOrWhiteSpace(referencia))
        {
            return false;
        }

        // Grupos de dígitos; dos grupos son vecinos si solo los separan de 1 a 2 signos que no son letra ni dígito.
        var cadenas = new List<List<string>>();
        var actual = new List<string>();
        var i = 0;
        while (i < referencia.Length)
        {
            if (!char.IsAsciiDigit(referencia[i]))
            {
                i++;
                continue;
            }

            var inicio = i;
            while (i < referencia.Length && char.IsAsciiDigit(referencia[i]))
            {
                i++;
            }

            var grupo = referencia[inicio..i];
            var hueco = 0;
            var k = inicio - 1;
            while (k >= 0 && !char.IsLetterOrDigit(referencia[k]))
            {
                hueco++;
                k--;
            }

            var pegado = actual.Count > 0 && k >= 0 && char.IsAsciiDigit(referencia[k]) && hueco is >= 1 and <= 2;
            if (!pegado && actual.Count > 0)
            {
                cadenas.Add(actual);
                actual = [];
            }

            actual.Add(grupo);
        }

        if (actual.Count > 0)
        {
            cadenas.Add(actual);
        }

        foreach (var cadena in cadenas)
        {
            for (var a = 0; a < cadena.Count; a++)
            {
                var digitos = new System.Text.StringBuilder();
                for (var b = a; b < cadena.Count; b++)
                {
                    _ = digitos.Append(cadena[b]);
                    if (digitos.Length > 19)
                    {
                        break;
                    }

                    if (digitos.Length >= 13 && PasaLuhn(digitos.ToString()))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool PasaLuhn(string digitos)
    {
        var suma = 0;
        var doble = false;
        for (var i = digitos.Length - 1; i >= 0; i--)
        {
            var d = digitos[i] - '0';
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
