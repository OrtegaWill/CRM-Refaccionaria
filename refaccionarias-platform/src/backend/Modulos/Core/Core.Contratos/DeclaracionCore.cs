using Plataforma.Compartido.Modulos;

namespace Plataforma.Core.Contratos;

/// <summary>Permisos que declara CORE (SPEC-CORE-001 §5). Los mismos códigos viajan en la migración <c>core/0003</c>.</summary>
public static class PermisosDeCore
{
    public const string SucursalAdministrar = "core.sucursal.administrar";
    public const string UsuarioAdministrar = "core.usuario.administrar";
    public const string RolAdministrar = "core.rol.administrar";
    public const string BitacoraConsultar = "core.bitacora.consultar";
    public const string ParametroEditar = "core.parametro.editar";
    public const string FolioAdministrar = "core.folio.administrar";
    public const string ModuloHabilitar = "core.modulo.habilitar";
    public const string RespaldoConsultar = "core.respaldo.consultar";

    /// <summary>
    /// Los permisos de administración solo valen si la asignación que los concede cubre toda la empresa (DEC-099, punto 8): una
    /// asignación de una sola sucursal no los concede.
    /// </summary>
    public static bool ExigeAlcanceDeEmpresa(string permiso) =>
        permiso is SucursalAdministrar or UsuarioAdministrar or RolAdministrar
            or BitacoraConsultar or ParametroEditar or FolioAdministrar or ModuloHabilitar or RespaldoConsultar;
}

/// <summary>
/// Campos de la bitácora que solo se entregan con un permiso (SPEC-CORE-002 §9; DEC-195, pregunta 32). Los declara cada módulo y los
/// registra como servicio; CORE los oculta por nombre sin saber qué significan. Con <paramref name="Entidad"/>, solo en los registros
/// de esa entidad; sin ella, en toda la bitácora.
/// </summary>
public sealed record CamposReservadosDeBitacora(string Permiso, IReadOnlyList<string> Campos, string? Entidad = null);

/// <summary>Declaración del módulo CORE: sin dependencias, con los permisos de administración de SPEC-CORE-001 y los de SPEC-CORE-002 §5.1.</summary>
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
            new(PermisosDeCore.BitacoraConsultar, "Consultar la bitácora", ExigeAlcanceDeEmpresa: true, RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeCore.ParametroEditar, "Editar parámetros y catálogos generales", ExigeAlcanceDeEmpresa: true, RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeCore.FolioAdministrar, "Administrar series de folios", ExigeAlcanceDeEmpresa: true, RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeCore.ModuloHabilitar, "Habilitar y deshabilitar módulos", ExigeAlcanceDeEmpresa: true, RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeCore.RespaldoConsultar, "Consultar el estado del respaldo", ExigeAlcanceDeEmpresa: true, RolesSemilla: [RolAdministradorDeEmpresa]),
        ]);

    /// <summary>Nombre del rol semilla que trae los permisos de administración (core/0003).</summary>
    public const string RolAdministradorDeEmpresa = "Administrador de empresa";
}
