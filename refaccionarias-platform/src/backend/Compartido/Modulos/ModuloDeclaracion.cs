namespace Plataforma.Compartido.Modulos;

/// <summary>
/// Cómo se exige el acceso a una ruta. Toda ruta declara un permiso o se marca de forma expresa
/// como sin sesión. En IT-001 solo se declara; la evaluación llega con la sesión.
/// </summary>
public sealed record AccesoRuta(string? Permiso, bool SinSesion)
{
    public static AccesoRuta ConPermiso(string permiso) => new(permiso, false);

    public static AccesoRuta SinSesionExpresa { get; } = new(null, true);

    /// <summary>Tiene exactamente una de las dos declaraciones.</summary>
    public bool EsValido => SinSesion ? Permiso is null : !string.IsNullOrWhiteSpace(Permiso);
}

/// <summary>Una ruta del módulo: método HTTP, patrón relativo a <c>/api/v1/{modulo}</c> y su acceso.</summary>
public sealed record RutaDeclarada(string Metodo, string Patron, AccesoRuta Acceso);

/// <summary>
/// Lo que un módulo declara de sí mismo: código, dependencias obligatorias, permisos que
/// introduce y rutas que expone. La habilitación por sucursal es de SPEC-CORE-002.
/// </summary>
public sealed record ModuloDeclaracion(
    string Codigo,
    IReadOnlyList<string> Dependencias,
    IReadOnlyList<string> Permisos,
    IReadOnlyList<RutaDeclarada> Rutas);
