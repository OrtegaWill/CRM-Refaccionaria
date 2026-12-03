namespace Plataforma.Fiscal.Dominio.Armado;

/// <summary>Aritmética del armado en millonésimas de peso con enteros, sin punto flotante (SPEC-FIS-001 §6.1 punto 10).</summary>
internal static class Micros
{
    public const long Centavo = 10_000;
    public const long Peso = 1_000_000;

    public static long De(decimal valor)
    {
        var m = valor * Peso;
        if (m != decimal.Truncate(m))
        {
            throw new ArgumentOutOfRangeException(nameof(valor), valor, "Más de seis decimales.");
        }

        return (long)m;
    }

    public static decimal A(long micros) => new decimal(micros) / Peso;

    public static long TasaDe(decimal porcentaje)
    {
        var m = porcentaje * 10_000m;
        if (m != decimal.Truncate(m))
        {
            throw new ArgumentOutOfRangeException(nameof(porcentaje), porcentaje, "La tasa excede seis decimales.");
        }

        return (long)m;
    }

    public static long Piso(long a, long b)
    {
        var q = a / b;
        return a % b != 0 && (a < 0) != (b < 0) ? q - 1 : q;
    }

    public static long Techo(long a, long b) => -Piso(-a, b);

    public static long Mod(long a, long b) => a - (Piso(a, b) * b);

    /// <summary>Redondeo a centavos, mitad hacia arriba, de un importe en millonésimas. Devuelve centavos.</summary>
    public static long Centavos(long micros) => Piso(micros + (Centavo / 2), Centavo);

    /// <summary>Lo menos que hay que sumar para que el redondeo a centavos suba uno; 0.01 si da cero.</summary>
    public static long Sube(long x)
    {
        var r = Mod((Centavo / 2) - x, Centavo);
        return r == 0 ? Centavo : r;
    }

    /// <summary>Lo menos que hay que restar para que el redondeo a centavos baje uno.</summary>
    public static long Baja(long x) => Mod(x - (Centavo / 2), Centavo) + 1;

    /// <summary>Base × tasa, redondeado a seis decimales, mitad hacia arriba. La tasa va en millonésimas de fracción (0.16 = 160000).</summary>
    public static long Impuesto(long baseMicros, long tasa) => Piso((baseMicros * tasa) + (Peso / 2), Peso);

    public static string Escribir(decimal valor, int decimales) => valor.ToString("F" + decimales, System.Globalization.CultureInfo.InvariantCulture);
}
