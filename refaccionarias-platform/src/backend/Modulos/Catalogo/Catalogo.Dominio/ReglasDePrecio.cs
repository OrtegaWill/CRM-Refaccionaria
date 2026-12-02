namespace Plataforma.Catalogo.Dominio;

/// <summary>Cómo se redondea el resultado de un ajuste de precio (DEC-116 punto 6).</summary>
public enum Redondeo
{
    /// <summary>A dos decimales (BR-CAT-006).</summary>
    Centavo,

    /// <summary>Al entero más cercano: termina en .00.</summary>
    Entero,

    /// <summary>Al .50 más cercano: termina en .00 o en .50.</summary>
    Medio,
}

public enum TipoDeAjuste
{
    Porcentaje,
    Importe,
}

/// <summary>Un precio con su vigencia, tal como lo necesita la regla de resolución (§6.1).</summary>
public sealed record PrecioEnVigencia(Guid Id, decimal Importe, DateTimeOffset VigenteDesde, DateTimeOffset? VigenteHasta, bool Activo = true);

/// <summary>Reglas puras de precios: resolución del precio vigente, ajustes y redondeo. Sin acceso a datos.</summary>
public static class ReglasDePrecio
{
    public const int Decimales = 2;

    /// <summary>
    /// El precio cuya vigencia contiene la fecha (§6.1): desde incluido, hasta excluido, solo los activos. Si hay más de uno (no debería
    /// por la restricción de la base), rige el de inicio más reciente (DEC-116 punto 5). Sin registro, nulo.
    /// </summary>
    public static PrecioEnVigencia? ResolverVigente(IEnumerable<PrecioEnVigencia> precios, DateTimeOffset fecha)
    {
        ArgumentNullException.ThrowIfNull(precios);
        return precios
            .Where(p => p.Activo && p.VigenteDesde <= fecha && (p.VigenteHasta is null || fecha < p.VigenteHasta))
            .OrderByDescending(p => p.VigenteDesde)
            .FirstOrDefault();
    }

    public static decimal Redondear(decimal importe, Redondeo redondeo) => redondeo switch
    {
        Redondeo.Centavo => Math.Round(importe, Decimales, MidpointRounding.AwayFromZero),
        Redondeo.Entero => Math.Round(importe, 0, MidpointRounding.AwayFromZero),
        Redondeo.Medio => Math.Round(importe * 2m, 0, MidpointRounding.AwayFromZero) / 2m,
        _ => throw new ArgumentOutOfRangeException(nameof(redondeo)),
    };

    /// <summary>
    /// Aplica un ajuste al importe vigente: <c>porcentaje</c> suma o resta ese porcentaje (negativo baja) e <c>importe</c> suma o resta un
    /// importe fijo. El resultado se redondea; el cálculo puede dar un número negativo y quien llama decide rechazarlo.
    /// </summary>
    public static decimal Ajustar(decimal importe, TipoDeAjuste tipo, decimal valor, Redondeo redondeo)
    {
        var bruto = tipo == TipoDeAjuste.Porcentaje ? importe + (importe * valor / 100m) : importe + valor;
        return Redondear(bruto, redondeo);
    }
}

/// <summary>El resultado de separar o sumar el impuesto de un precio.</summary>
public sealed record DesgloseDePrecio(decimal Base, decimal Impuesto, decimal Total);

/// <summary>Redondeo con impuesto incluido y desglosado (SPEC-CAT-001 §10, BR-CAT-006, BR-CAT-007): siempre a dos decimales.</summary>
public static class CalculoDeImpuesto
{
    /// <summary>
    /// Con <paramref name="incluido"/>, el importe ya trae el impuesto: se saca la base (<c>importe / (1 + tasas)</c>) y el impuesto es la
    /// diferencia, de modo que base más impuesto siempre suman el importe. Sin él, el importe es la base y se le suma el impuesto.
    /// <paramref name="tasas"/> son porcentajes (16 = 16 %).
    /// </summary>
    public static DesgloseDePrecio Desglosar(decimal importe, bool incluido, IEnumerable<decimal> tasas)
    {
        ArgumentNullException.ThrowIfNull(tasas);
        var suma = tasas.Sum() / 100m;
        if (incluido)
        {
            var total = Math.Round(importe, ReglasDePrecio.Decimales, MidpointRounding.AwayFromZero);
            var baseImponible = Math.Round(total / (1m + suma), ReglasDePrecio.Decimales, MidpointRounding.AwayFromZero);
            return new DesgloseDePrecio(baseImponible, total - baseImponible, total);
        }

        var b = Math.Round(importe, ReglasDePrecio.Decimales, MidpointRounding.AwayFromZero);
        var impuesto = Math.Round(b * suma, ReglasDePrecio.Decimales, MidpointRounding.AwayFromZero);
        return new DesgloseDePrecio(b, impuesto, b + impuesto);
    }
}
