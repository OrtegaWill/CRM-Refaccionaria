namespace Plataforma.Compartido.Modulos;

/// <summary>
/// Cómo se exige el acceso a una ruta. Toda ruta declara un permiso o se marca de forma expresa
/// como sin sesión, al mapearla (<c>.ConPermiso(...)</c> o <c>.SinSesion()</c>; DEC-067). Hoy solo se declara;
/// la evaluación llega con la sesión.
/// </summary>
public sealed record AccesoRuta(string? Permiso, bool SinSesion)
{
    public static AccesoRuta ConPermiso(string permiso) => new(permiso, false);

    public static AccesoRuta SinSesionExpresa { get; } = new(null, true);

    /// <summary>Tiene exactamente una de las dos declaraciones.</summary>
    public bool EsValido => SinSesion ? Permiso is null : !string.IsNullOrWhiteSpace(Permiso);
}

/// <summary>
/// Lo que un módulo declara de sí mismo: código, dependencias obligatorias y permisos que introduce.
/// Las rutas no se declaran aquí: cada ruta lleva su permiso como metadato donde se mapea (DEC-067), y el
/// verificador de arranque lee las rutas reales. La habilitación por sucursal es de SPEC-CORE-002.
/// </summary>
public sealed record ModuloDeclaracion(
    string Codigo,
    IReadOnlyList<string> Dependencias,
    IReadOnlyList<string> Permisos);
