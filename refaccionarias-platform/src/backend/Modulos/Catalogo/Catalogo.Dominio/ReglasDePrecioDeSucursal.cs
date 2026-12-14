using Plataforma.Catalogo.Contratos;

namespace Plataforma.Catalogo.Dominio;

/// <summary>Una política de precio de sucursal (SPEC-CAT-002 §4): variación en porcentaje sobre el precio de la empresa; sin categoría, vale para toda la lista.</summary>
public sealed record PoliticaDePrecioSucursal(Guid Id, Guid? CategoriaId, decimal VariacionMinPct, decimal VariacionMaxPct, bool Activa, DateTimeOffset VigenteDesde);

/// <summary>Rango admitido para el precio de sucursal, ya redondeado al centavo: lo que se compara es lo que se muestra.</summary>
public sealed record RangoDePrecio(decimal Minimo, decimal Maximo);

/// <summary>Reglas puras del precio de sucursal (SPEC-CAT-002 §7, BR-CAT-003; IT-596). Sin acceso a datos.</summary>
public static class ReglasDePrecioDeSucursal
{
    /// <summary>
    /// La política que rige en <paramref name="fecha"/> para un concepto de <paramref name="categoriaId"/>: solo activas y con <c>vigenteDesde</c> alcanzado; la de
    /// la categoría del concepto gana sobre la de la lista (sin categoría). Sin ninguna, nulo: no se inventa un rango.
    /// </summary>
    public static PoliticaDePrecioSucursal? Aplicable(IEnumerable<PoliticaDePrecioSucursal> politicas, Guid? categoriaId, DateTimeOffset fecha)
    {
        ArgumentNullException.ThrowIfNull(politicas);
        var vigentes = politicas.Where(p => p.Activa && p.VigenteDesde <= fecha).ToList();
        return (categoriaId is { } k ? vigentes.FirstOrDefault(p => p.CategoriaId == k) : null) ?? vigentes.FirstOrDefault(p => p.CategoriaId is null);
    }

    /// <summary>
    /// <c>[P × (1 + min%), P × (1 + max%)]</c> sobre el precio de la empresa. El mínimo se redondea hacia arriba y el máximo hacia abajo, al centavo (IT-596 D1):
    /// así nunca se acepta un importe que la pantalla muestra fuera del rango.
    /// </summary>
    public static RangoDePrecio Rango(decimal precioEmpresa, PoliticaDePrecioSucursal politica)
    {
        ArgumentNullException.ThrowIfNull(politica);
        var minimo = precioEmpresa * (1m + (politica.VariacionMinPct / 100m));
        var maximo = precioEmpresa * (1m + (politica.VariacionMaxPct / 100m));
        return new RangoDePrecio(Math.Ceiling(minimo * 100m) / 100m, Math.Floor(maximo * 100m) / 100m);
    }

    /// <summary>
    /// Resolución del precio (SPEC-CAT-002 §6; IT-603): el de la sucursal se usa solo si hay una política aplicable en <paramref name="fecha"/> y el importe queda dentro de su
    /// rango sobre <paramref name="precioEmpresa"/> (el de la empresa en esa misma fecha). Si no, el de la empresa. Devuelve el importe y su origen (<see cref="OrigenesDePrecio"/>).
    /// </summary>
    public static (decimal Importe, string Origen) Resolver(
        decimal precioEmpresa, decimal? precioSucursal, IEnumerable<PoliticaDePrecioSucursal> politicas, Guid? categoriaId, DateTimeOffset fecha)
    {
        ArgumentNullException.ThrowIfNull(politicas);
        return precioSucursal is { } importe && Aplicable(politicas, categoriaId, fecha) is { } politica && Dentro(importe, Rango(precioEmpresa, politica))
            ? (importe, OrigenesDePrecio.Sucursal)
            : (precioEmpresa, OrigenesDePrecio.Empresa);
    }

    /// <summary>Los dos límites entran (AC-V2-02: 105.00 pasa, 106.00 no).</summary>
    public static bool Dentro(decimal importe, RangoDePrecio rango)
    {
        ArgumentNullException.ThrowIfNull(rango);
        return importe >= rango.Minimo && importe <= rango.Maximo;
    }
}
