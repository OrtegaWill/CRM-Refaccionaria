namespace Plataforma.Core.Contratos;

/// <summary>
/// Un permiso que el usuario tiene en la sucursal de la sesión. <see cref="Limite"/> nulo significa que no hay tope: lo
/// concede un rol sin límite o el permiso no admite uno (SPEC-CORE-001 §6, punto 3).
/// </summary>
public sealed record PermisoConcedido(string Permiso, decimal? Limite);

/// <summary>El resultado de evaluar los permisos de una sesión: cada permiso una sola vez, con el límite que rige.</summary>
public sealed class ConjuntoDePermisos
{
    private readonly Dictionary<string, PermisoConcedido> _porPermiso;

    public ConjuntoDePermisos(IEnumerable<PermisoConcedido> concedidos)
    {
        ArgumentNullException.ThrowIfNull(concedidos);
        _porPermiso = concedidos.ToDictionary(c => c.Permiso, StringComparer.Ordinal);
    }

    public static ConjuntoDePermisos Vacio { get; } = new([]);

    /// <summary>Los permisos concedidos, ordenados por código.</summary>
    public IReadOnlyList<PermisoConcedido> Concedidos => [.. _porPermiso.Values.OrderBy(c => c.Permiso, StringComparer.Ordinal)];

    public bool Tiene(string permiso) => _porPermiso.ContainsKey(permiso);

    /// <returns>El permiso con su límite, o nulo si el usuario no lo tiene.</returns>
    public PermisoConcedido? De(string permiso) => _porPermiso.GetValueOrDefault(permiso);
}

/// <summary>
/// Permisos del usuario de la petición en curso (SPEC-CORE-001 §11). Se consultan a la base en cada petición y nunca viajan
/// en el token (ADR-010): un cambio de rol surte efecto en la petición siguiente.
/// </summary>
public interface IPermisos
{
    /// <summary>Los permisos de la sesión de la petición. Dentro de una petición se calculan una sola vez.</summary>
    Task<ConjuntoDePermisos> DeLaSesionAsync(CancellationToken cancelacion);

    Task<bool> TieneAsync(string permiso, CancellationToken cancelacion);
}
