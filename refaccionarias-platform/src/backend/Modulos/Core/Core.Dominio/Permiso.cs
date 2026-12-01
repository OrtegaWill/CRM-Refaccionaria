namespace Plataforma.Core.Dominio;

/// <summary>
/// Una operación que un módulo declara (FR-CORE-008): <c>modulo.recurso.operacion</c>. Es dato de referencia de la plataforma
/// (migración <c>core/0003</c>); no se crea ni se edita desde la API.
/// </summary>
public sealed class Permiso : EntidadDeCore
{
    private Permiso()
    {
    }

    public string Codigo { get; private set; } = string.Empty;

    public string Modulo { get; private set; } = string.Empty;

    public string Descripcion { get; private set; } = string.Empty;

    /// <summary>Si el permiso admite un límite numérico (por ejemplo, un porcentaje máximo). Ninguno de CORE lo admite.</summary>
    public bool AdmiteLimite { get; private set; }
}

/// <summary>Un permiso concedido por un rol, con su límite cuando aplica. Nulo significa sin límite.</summary>
public sealed class RolPermiso : EntidadDeCore
{
    private RolPermiso()
    {
    }

    public Guid RolId { get; private set; }

    public Guid PermisoId { get; private set; }

    public decimal? Limite { get; private set; }

    public static RolPermiso Crear(Guid id, Guid rolId, Guid permisoId, decimal? limite, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        var concesion = new RolPermiso { RolId = rolId, PermisoId = permisoId, Limite = limite };
        concesion.MarcarCreada(id, ahora, origen);
        return concesion;
    }
}
