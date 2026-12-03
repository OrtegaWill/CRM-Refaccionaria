using System.Globalization;
using System.Numerics;

namespace Plataforma.Pruebas.Unitarias.Ventas;

/// <summary>
/// Una fracción exacta de enteros grandes. Sirve para calcular una venta aparte del código de producción (IT-040 criterio 1): aquí no hay <c>decimal</c>, ni su división,
/// ni <c>Math.Round</c>; solo numerador, denominador y un redondeo de la mitad hacia arriba hecho con enteros.
/// </summary>
internal readonly record struct Racional(BigInteger Numerador, BigInteger Denominador)
{
    public static Racional Cero { get; } = new(BigInteger.Zero, BigInteger.One);

    public static Racional De(decimal valor)
    {
        // Del texto, no de la aritmética decimal: «12.3400» es 123400 / 10000.
        var texto = valor.ToString(CultureInfo.InvariantCulture);
        var punto = texto.IndexOf('.', StringComparison.Ordinal);
        var decimales = punto < 0 ? 0 : texto.Length - punto - 1;
        return new Racional(BigInteger.Parse(texto.Replace(".", string.Empty, StringComparison.Ordinal), CultureInfo.InvariantCulture), BigInteger.Pow(10, decimales));
    }

    public static Racional operator +(Racional a, Racional b) => new((a.Numerador * b.Denominador) + (b.Numerador * a.Denominador), a.Denominador * b.Denominador);

    public static Racional operator -(Racional a, Racional b) => new((a.Numerador * b.Denominador) - (b.Numerador * a.Denominador), a.Denominador * b.Denominador);

    public static Racional operator *(Racional a, Racional b) => new(a.Numerador * b.Numerador, a.Denominador * b.Denominador);

    public static Racional operator /(Racional a, Racional b) => new(a.Numerador * b.Denominador, a.Denominador * b.Numerador);

    /// <summary>El valor con <paramref name="decimales"/> decimales, con la mitad lejos del cero. Los importes de una venta nunca son negativos.</summary>
    public decimal Redondear(int decimales)
    {
        var escala = BigInteger.Pow(10, decimales);
        var cociente = BigInteger.DivRem(Numerador * escala, Denominador, out var resto);
        if (BigInteger.Abs(resto) * 2 >= BigInteger.Abs(Denominador))
        {
            cociente += Numerador.Sign * Denominador.Sign;
        }

        return decimal.Parse(cociente.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) / (decimal)escala;
    }
}

/// <summary>Una línea tal como la entiende el cálculo independiente: cantidad, precio que se usa, porcentaje de descuento ya elegido y tasas.</summary>
internal sealed record LineaIndependiente(decimal Cantidad, decimal Precio, decimal Descuento, IReadOnlyList<decimal> Tasas);

internal sealed record ResultadoIndependiente(IReadOnlyList<decimal> Importes, IReadOnlyList<decimal> Bases, IReadOnlyList<decimal> ImpuestosPorLinea, decimal Subtotal, decimal Impuestos, decimal Total);

/// <summary>
/// La venta calculada con fracciones exactas (DEC-142): los importes de cada línea a seis decimales, nunca a centavos; el total del documento es la suma de esos importes
/// llevada a centavos una sola vez.
/// </summary>
internal static class VentaIndependiente
{
    private static readonly Racional Cien = Racional.De(100m);

    public static ResultadoIndependiente Calcular(IReadOnlyList<LineaIndependiente> lineas, bool incluido)
    {
        var importes = new List<decimal>();
        var bases = new List<decimal>();
        var impuestos = new List<decimal>();
        var sumaTotal = Racional.Cero;
        var sumaImpuestos = Racional.Cero;
        foreach (var l in lineas)
        {
            var importe = (Racional.De(l.Cantidad) * Racional.De(l.Precio) * (Cien - Racional.De(l.Descuento)) / Cien).Redondear(6);
            var tasas = l.Tasas.Aggregate(Racional.Cero, (a, t) => a + Racional.De(t));
            decimal baseGravable;
            decimal impuesto;
            if (incluido)
            {
                baseGravable = (Racional.De(importe) * Cien / (Cien + tasas)).Redondear(6);
                impuesto = (Racional.De(importe) - Racional.De(baseGravable)).Redondear(6);
                sumaTotal += Racional.De(importe);
            }
            else
            {
                baseGravable = importe;
                impuesto = l.Tasas.Aggregate(Racional.Cero, (a, t) => a + Racional.De((Racional.De(importe) * Racional.De(t) / Cien).Redondear(6))).Redondear(6);
                sumaTotal += Racional.De(importe) + Racional.De(impuesto);
            }

            sumaImpuestos += Racional.De(impuesto);
            importes.Add(importe);
            bases.Add(baseGravable);
            impuestos.Add(impuesto);
        }

        var total = sumaTotal.Redondear(2);
        var totalImpuestos = sumaImpuestos.Redondear(2);
        return new ResultadoIndependiente(importes, bases, impuestos, (Racional.De(total) - Racional.De(totalImpuestos)).Redondear(2), totalImpuestos, total);
    }

    /// <summary>La suma exacta, sin ningún redondeo intermedio, de cantidad × precio × (1 − descuento) × (1 + tasas), llevada a centavos. Vale cuando ningún importe pasa de seis decimales.</summary>
    public static decimal TotalSinRedondeosIntermedios(IReadOnlyList<LineaIndependiente> lineas, bool incluido)
    {
        var suma = Racional.Cero;
        foreach (var l in lineas)
        {
            var importe = Racional.De(l.Cantidad) * Racional.De(l.Precio) * (Cien - Racional.De(l.Descuento)) / Cien;
            suma += incluido ? importe : importe * (Cien + l.Tasas.Aggregate(Racional.Cero, (a, t) => a + Racional.De(t))) / Cien;
        }

        return suma.Redondear(2);
    }
}
