namespace Plataforma.Reportes.Dominio;

/// <summary>Cómo se obtiene un total cuando varias sucursales se juntan (<c>alcance=empresa</c>, SPEC-REP-001 §6.1 punto 1).</summary>
public enum NaturalezaDeTotal
{
    /// <summary>Un importe, una cuenta o un conteo que pertenece a una sola sucursal: se suma.</summary>
    Suma,

    /// <summary>Un porcentaje, promedio o máximo: nunca se suma; se recalcula con <see cref="TotalDeReporte.Formula"/> a partir de los totales base ya sumados.</summary>
    Derivado,

    /// <summary>Un total que no sale de los demás (un conteo distinto, un promedio ponderado con una base que el reporte no muestra): se pide al módulo dueño con todas las sucursales a la vez.</summary>
    DeTodoElAlcance,
}

/// <summary>
/// La declaración de un total del reporte (SPEC-REP-001 §6.1, precisiones al construir). Todo total que un reporte devuelve está declarado aquí, con su naturaleza: uno sin declarar no se puede juntar entre
/// sucursales y la consulta falla. <c>Titulo</c> y <c>Tipo</c> solo van en los totales que no son una columna. <c>EsCosto</c>: no viaja sin <c>cat.costo.consultar</c>.
/// </summary>
public sealed record TotalDeReporte(string Clave, NaturalezaDeTotal Naturaleza, Func<IReadOnlyDictionary<string, object?>, object?>? Formula = null, string? Titulo = null, string? Tipo = null, bool EsCosto = false)
{
    public static TotalDeReporte Suma(string clave, string? titulo = null, string? tipo = null, bool esCosto = false) => new(clave, NaturalezaDeTotal.Suma, null, titulo, tipo, esCosto);

    public static IEnumerable<TotalDeReporte> Sumas(params string[] claves) => claves.Select(c => Suma(c));

    public static TotalDeReporte Derivado(string clave, Func<IReadOnlyDictionary<string, object?>, object?> formula, string? titulo = null, string? tipo = null, bool esCosto = false) =>
        new(clave, NaturalezaDeTotal.Derivado, formula, titulo, tipo, esCosto);

    public static TotalDeReporte DeTodo(string clave, string? titulo = null, string? tipo = null, bool esCosto = false) => new(clave, NaturalezaDeTotal.DeTodoElAlcance, null, titulo, tipo, esCosto);

    /// <summary>Porcentaje con dos decimales, mitad hacia arriba; <c>null</c> si el divisor no es mayor que cero (§6.1 punto 1). Es la misma regla que usa una sola sucursal.</summary>
    public static decimal? Porcentaje(decimal parte, decimal divisor) => divisor > 0 ? Math.Round(100m * parte / divisor, 2, MidpointRounding.AwayFromZero) : null;
}
