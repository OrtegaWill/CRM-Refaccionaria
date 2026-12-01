using Plataforma.Compartido.Modulos;

namespace Plataforma.Core.Contratos;

/// <summary>Permisos que declara CORE (SPEC-CORE-001 §5). Los mismos códigos viajan en la migración <c>core/0003</c>.</summary>
public static class PermisosDeCore
{
    public const string SucursalAdministrar = "core.sucursal.administrar";
    public const string UsuarioAdministrar = "core.usuario.administrar";
    public const string RolAdministrar = "core.rol.administrar";

    /// <summary>
    /// Los permisos de administración solo valen si la asignación que los concede cubre toda la empresa (DEC-099, punto 8): una
    /// asignación de una sola sucursal no los concede.
    /// </summary>
    public static bool ExigeAlcanceDeEmpresa(string permiso) =>
        permiso is SucursalAdministrar or UsuarioAdministrar or RolAdministrar;
}

/// <summary>Declaración del módulo CORE: sin dependencias y con los tres permisos de administración.</summary>
public static class DeclaracionCore
{
    public const string Codigo = "core";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: [],
        Permisos:
        [
            new(PermisosDeCore.SucursalAdministrar, "Administrar empresas y sucursales", ExigeAlcanceDeEmpresa: true, RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeCore.UsuarioAdministrar, "Administrar usuarios y sus asignaciones de rol", ExigeAlcanceDeEmpresa: true, RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeCore.RolAdministrar, "Administrar roles y sus permisos", ExigeAlcanceDeEmpresa: true, RolesSemilla: [RolAdministradorDeEmpresa]),
        ]);

    /// <summary>Nombre del rol semilla que trae los permisos de administración (core/0003).</summary>
    public const string RolAdministradorDeEmpresa = "Administrador de empresa";
}
