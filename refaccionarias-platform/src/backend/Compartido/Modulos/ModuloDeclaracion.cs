namespace Plataforma.Compartido.Modulos;

/// <summary>
/// Cómo se exige el acceso a una ruta. Toda ruta declara una de tres cosas al mapearla (DEC-067): un permiso
/// (<c>.ConPermiso(...)</c>), solo una sesión válida (<c>.ConSesion()</c>) o ninguna sesión (<c>.SinSesion()</c>). El canal de
/// peticiones del anfitrión la evalúa en cada petición (SPEC-CORE-001 §9).
/// </summary>
/// <param name="Permiso">Permiso que exige la ruta; nulo si no exige ninguno.</param>
/// <param name="SinSesion">La ruta no exige sesión.</param>
/// <param name="SoloSesion">La ruta exige sesión válida y ningún permiso concreto (por ejemplo, consultar los permisos propios).</param>
/// <param name="PermiteConCambioDeContrasenaPendiente">
/// Solo para rutas con <paramref name="SoloSesion"/>: sigue disponible mientras el usuario deba cambiar su contraseña
/// (FR-CORE-005). Todas las demás se bloquean hasta que la cambie.
/// </param>
public sealed record AccesoRuta(string? Permiso, bool SinSesion, bool SoloSesion = false, bool PermiteConCambioDeContrasenaPendiente = false)
{
    public static AccesoRuta ConPermiso(string permiso) => new(permiso, false);

    public static AccesoRuta SinSesionExpresa { get; } = new(null, true);

    public static AccesoRuta ConSesionSola(bool permiteConCambioPendiente) => new(null, false, true, permiteConCambioPendiente);

    /// <summary>Tiene exactamente una de las tres declaraciones.</summary>
    public bool EsValido =>
        (SinSesion, SoloSesion, !string.IsNullOrWhiteSpace(Permiso)) switch
        {
            (true, false, false) => Permiso is null && !PermiteConCambioDeContrasenaPendiente,
            (false, true, false) => Permiso is null,
            (false, false, true) => !PermiteConCambioDeContrasenaPendiente,
            _ => false,
        };
}

/// <summary>
/// Un permiso que un módulo declara en su código (hueco 5 de SC-010): código <c>modulo.recurso.accion</c>, descripción y si admite
/// un límite numérico. CORE lo da de alta o lo actualiza en <c>core_permiso</c> al arrancar. <paramref name="ExigeAlcanceDeEmpresa"/>
/// marca los de administración, que solo concede una asignación con alcance de toda la empresa (DEC-099, punto 8).
/// <paramref name="RolesSemilla"/> son los roles semilla que lo traen de origen (por nombre).
/// </summary>
public sealed record PermisoDeclarado(
    string Codigo,
    string Descripcion,
    bool AdmiteLimite = false,
    bool ExigeAlcanceDeEmpresa = false,
    IReadOnlyList<string>? RolesSemilla = null)
{
    /// <summary>Un código solo, con el código mismo como descripción (módulos de prueba).</summary>
    public static implicit operator PermisoDeclarado(string codigo) => new(codigo, codigo);

    public IReadOnlyList<string> RolesDeOrigen => RolesSemilla ?? [];
}

/// <summary>
/// Lo que un módulo declara de sí mismo: código, dependencias obligatorias y permisos que introduce.
/// Las rutas no se declaran aquí: cada ruta lleva su permiso como metadato donde se mapea (DEC-067), y el
/// verificador de arranque lee las rutas reales. La habilitación por sucursal es de SPEC-CORE-002.
/// </summary>
public sealed record ModuloDeclaracion(
    string Codigo,
    IReadOnlyList<string> Dependencias,
    IReadOnlyList<PermisoDeclarado> Permisos)
{
    public bool DeclaraPermiso(string codigo) => Permisos.Any(p => p.Codigo == codigo);
}

/// <summary>
/// DEC-155: regla única de qué permisos puede usar una ruta de un módulo. Son los que declara el propio módulo o los que declara
/// una de sus <see cref="ModuloDeclaracion.Dependencias"/> obligatorias directas que esté cargada. Cualquier otro no se acepta.
/// </summary>
public static class PermisosUsables
{
    public static bool PuedeUsar(ModuloDeclaracion modulo, string permiso, IEnumerable<ModuloDeclaracion> cargados)
    {
        ArgumentNullException.ThrowIfNull(modulo);
        ArgumentNullException.ThrowIfNull(cargados);
        if (modulo.DeclaraPermiso(permiso))
        {
            return true;
        }

        return cargados.Any(c => modulo.Dependencias.Contains(c.Codigo) && c.DeclaraPermiso(permiso));
    }
}
