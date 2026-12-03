namespace Plataforma.Ventas.Dominio;

/// <summary>Un impuesto de la línea vendida: su clave y el monto con los seis decimales con que se guardó.</summary>
public sealed record ImpuestoDeLineaVendida(string Clave, decimal Monto);

/// <summary>Lo que ya se devolvió de una línea en devoluciones anteriores (todo al centavo). <see cref="Impuestos"/> va en el mismo orden que los impuestos de la línea.</summary>
public sealed record YaDevueltoDeLinea(decimal Importe, decimal Base, IReadOnlyList<decimal> Impuestos)
{
    public static YaDevueltoDeLinea Nada(int impuestos) => new(0m, 0m, new decimal[impuestos]);
}

/// <summary>Lo que vale la parte devuelta de una línea: <c>Base + Σ Impuestos = Importe</c>, siempre al centavo.</summary>
public sealed record ParteDevuelta(decimal Importe, decimal Base, IReadOnlyList<decimal> Impuestos);

/// <summary>El reparto de lo devuelto en el orden fijo de SPEC-VEN-003 §5.1 (BR-VEN-010, BR-VEN-013).</summary>
public sealed record RepartoDeDevolucion(decimal SaldoPendiente, decimal Credito, decimal Caja, decimal SaldoFavorAplicado, decimal Anticipos)
{
    public decimal Total => SaldoPendiente + Credito + Caja + SaldoFavorAplicado + Anticipos;
}

/// <summary>
/// Cuánto vale lo devuelto y a quién se le devuelve (SPEC-VEN-003 §5.1, «Cuánto vale lo devuelto»). Funciones puras: no leen datos ni el reloj. Todo sale de la copia de
/// lo vendido en la línea (BR-VEN-007), nunca del catálogo vivo.
/// </summary>
public static class CalculoDeDevolucion
{
    /// <summary>
    /// El importe cobrado por la cantidad <paramref name="cantidad"/> de una línea, con su descuento e impuesto. Si con esto la línea queda devuelta por completo, es lo que falta
    /// para agotar su importe (el resto exacto): la suma de todas las partes de una línea es siempre su importe al centavo. Si no, es la parte proporcional redondeada a centavos,
    /// mitad hacia arriba. El primer impuesto absorbe el centavo sobrante, de modo que <c>base + Σ impuestos = importe</c>.
    /// </summary>
    /// <param name="vendida">Cantidad vendida de la línea.</param>
    /// <param name="devueltaAntes">Cantidad ya devuelta en partes anteriores.</param>
    /// <param name="cantidad">Cantidad que se devuelve ahora (mayor que cero y no más de lo devolvible).</param>
    /// <param name="baseLinea">Base gravable de la línea vendida (seis decimales).</param>
    /// <param name="impuestos">Los impuestos de la línea vendida, con sus montos (seis decimales).</param>
    /// <param name="ya">Lo ya devuelto de la línea, al centavo.</param>
    public static ParteDevuelta DeLinea(decimal vendida, decimal devueltaAntes, decimal cantidad, decimal baseLinea, IReadOnlyList<ImpuestoDeLineaVendida> impuestos, YaDevueltoDeLinea ya)
    {
        ArgumentNullException.ThrowIfNull(impuestos);
        ArgumentNullException.ThrowIfNull(ya);
        if (vendida <= 0 || cantidad <= 0 || devueltaAntes < 0 || devueltaAntes + cantidad > vendida)
        {
            throw new ArgumentOutOfRangeException(nameof(cantidad), "La cantidad devuelta debe ser mayor que cero y no exceder lo vendido menos lo devuelto (BR-VEN-013).");
        }

        var cobrado = baseLinea + impuestos.Sum(i => i.Monto);
        var ultima = devueltaAntes + cantidad == vendida;
        // Nunca negativa y nunca más de lo que falta: con importes de centavos y muchas piezas, el redondeo parte por parte puede pasarse; la parte se acota a lo que resta
        // y así la última cierra al centavo (lo devuelto en total es el importe de la línea).
        decimal Parte(decimal valor, decimal yaDevuelto)
        {
            var resta = Math.Max(0m, Centavos(valor) - yaDevuelto);
            return ultima ? resta : Math.Min(resta, Centavos(valor * cantidad / vendida));
        }

        var importe = Parte(cobrado, ya.Importe);
        if (impuestos.Count == 0)
        {
            return new ParteDevuelta(importe, importe, []);
        }

        var baseDevuelta = Parte(baseLinea, ya.Base);
        var montos = new decimal[impuestos.Count];
        for (var i = 1; i < montos.Length; i++)
        {
            montos[i] = Parte(impuestos[i].Monto, ya.Impuestos[i]);
        }

        montos[0] = importe - baseDevuelta - montos.Skip(1).Sum();
        return new ParteDevuelta(importe, baseDevuelta, montos);
    }

    public static decimal Centavos(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Reparte <paramref name="importe"/> en el orden fijo: 1) lo que aún falta por cobrar del documento; 2) lo que aún se debe a crédito; 3) de lo recibido, primero dinero de caja,
    /// luego saldo a favor aplicado y luego anticipos. Nunca se devuelve de una fuente más de lo que tiene. Si el resto no cabe en lo recibido, <see cref="RepartoDeDevolucion.Total"/>
    /// queda por debajo de <paramref name="importe"/> y quien llama responde el error (no se ajusta nada en silencio).
    /// </summary>
    public static RepartoDeDevolucion Repartir(decimal importe, decimal saldoPorPagar, decimal saldoACredito, decimal cajaDisponible, decimal saldoFavorDisponible, decimal anticiposDisponibles)
    {
        var resto = importe;
        decimal Tomar(decimal disponible)
        {
            var parte = Math.Max(0m, Math.Min(resto, disponible));
            resto -= parte;
            return parte;
        }

        return new RepartoDeDevolucion(Tomar(saldoPorPagar), Tomar(saldoACredito), Tomar(cajaDisponible), Tomar(saldoFavorDisponible), Tomar(anticiposDisponibles));
    }
}
