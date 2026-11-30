namespace Plataforma.Core.Dominio;

/// <summary>Nivel que cubre una asignación de rol (modelo-logico §2).</summary>
public enum TipoDeAlcance
{
    Organizacion,
    Empresa,
    Sucursal,
}

/// <summary>
/// Rol de un usuario con su alcance (FR-CORE-004). Una asignación a una organización cubre todas sus sucursales; a una
/// empresa, las de esa empresa; a una sucursal, solo esa (SPEC-CORE-001 §6, punto 3).
/// </summary>
public sealed class AsignacionRol : EntidadDeCore
{
    private AsignacionRol()
    {
    }

    public Guid UsuarioId { get; private set; }

    public Guid RolId { get; private set; }

    public TipoDeAlcance TipoAlcance { get; private set; }

    /// <summary>Identificador de la organización, la empresa o la sucursal, según <see cref="TipoAlcance"/>.</summary>
    public Guid AlcanceId { get; private set; }

    public static AsignacionRol Crear(
        Guid id, Guid usuarioId, Guid rolId, TipoDeAlcance tipoAlcance, Guid alcanceId, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        var asignacion = new AsignacionRol { UsuarioId = usuarioId, RolId = rolId, TipoAlcance = tipoAlcance, AlcanceId = alcanceId };
        asignacion.MarcarCreada(id, ahora, origen);
        return asignacion;
    }

    public static string NombreDeAlcance(TipoDeAlcance tipo) => tipo switch
    {
        TipoDeAlcance.Organizacion => "organizacion",
        TipoDeAlcance.Empresa => "empresa",
        TipoDeAlcance.Sucursal => "sucursal",
        _ => throw new ArgumentOutOfRangeException(nameof(tipo)),
    };

    public static TipoDeAlcance AlcanceDeNombre(string nombre) => nombre switch
    {
        "organizacion" => TipoDeAlcance.Organizacion,
        "empresa" => TipoDeAlcance.Empresa,
        "sucursal" => TipoDeAlcance.Sucursal,
        _ => throw new ArgumentOutOfRangeException(nameof(nombre), nombre, "Tipo de alcance desconocido."),
    };
}
