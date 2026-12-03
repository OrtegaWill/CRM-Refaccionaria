using System.Numerics;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// Costo promedio calculado aparte del código de producción (BR-INV-008, SC-013): enteros en diezmilésimas con BigInteger y redondeo de la mitad hacia afuera,
/// en lugar de la división decimal del servidor. Reproduce el libro de un producto en el orden de su secuencia con la existencia de todos los almacenes de la sucursal.
/// </summary>
internal static class CalculoIndependiente
{
    private static readonly BigInteger Diezmil = 10_000;

    public sealed record Paso(string Almacen, int Sentido, decimal Cantidad, decimal Costo, decimal PromedioGuardado);

    private static BigInteger Ticks(decimal valor) => new(decimal.Round(valor * 10_000m));

    /// <summary>Devuelve el promedio que debió quedar después de cada paso, comparable con <c>costo_promedio_resultante</c>.</summary>
    public static IReadOnlyList<decimal> Reproducir(IEnumerable<Paso> pasos)
    {
        var existenciaTotal = BigInteger.Zero;
        BigInteger? promedio = null;
        var resultado = new List<decimal>();
        foreach (var p in pasos)
        {
            var cantidad = Ticks(p.Cantidad);
            if (p.Sentido > 0)
            {
                var costo = Ticks(p.Costo);
                promedio = existenciaTotal <= 0 || promedio is null
                    ? costo
                    : DividirRedondeando((existenciaTotal * promedio.Value) + (cantidad * costo), existenciaTotal + cantidad);
            }

            existenciaTotal += p.Sentido * cantidad;
            resultado.Add((decimal)(promedio ?? BigInteger.Zero) / 10_000m);
        }

        return resultado;
    }

    /// <summary>La mitad se aleja del cero, como <c>MidpointRounding.AwayFromZero</c>, pero con enteros.</summary>
    private static BigInteger DividirRedondeando(BigInteger numerador, BigInteger denominador)
    {
        var cociente = BigInteger.DivRem(numerador, denominador, out var resto);
        return BigInteger.Abs(resto) * 2 >= BigInteger.Abs(denominador) ? cociente + (numerador.Sign * denominador.Sign) : cociente;
    }
}
