using Plataforma.Compartido.Modulos;

namespace Plataforma.Sincronizacion.Contratos;

/// <summary>Permisos que declara SYN (SPEC-SYN-001 §5). Se registran en <c>core_permiso</c> al arrancar (hueco 5 de SC-010).</summary>
public static class PermisosDeSincronizacion
{
    public const string DispositivoAdministrar = "syn.dispositivo.administrar";

    /// <summary>Enlace de la sucursal con el central: códigos, suspender, reactivar y revocar (SPEC-SYN-002 §10; SC-034, D-01).</summary>
    public const string EnlaceAdministrar = "syn.enlace.administrar";

    public const string RevisionResolver = "syn.revision.resolver";

    public const string VersionPublicar = "syn.version.publicar";

    public const string EstadoConsultar = "syn.estado.consultar";
}

/// <summary>Declaración del módulo SYN: depende de CORE y declara el permiso de administrar PCs y los cuatro del central (SPEC-SYN-002 §10), con alcance de toda la empresa (DEC-099, punto 8).</summary>
public static class DeclaracionSincronizacion
{
    public const string Codigo = "syn";

    /// <summary>Nombre del rol semilla que trae el permiso (core/0003).</summary>
    public const string RolAdministradorDeEmpresa = "Administrador de empresa";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["core"],
        Permisos:
        [
            new(
                PermisosDeSincronizacion.DispositivoAdministrar,
                "Administrar las PC autorizadas de la sucursal",
                ExigeAlcanceDeEmpresa: true,
                RolesSemilla: [RolAdministradorDeEmpresa]),
            new(
                PermisosDeSincronizacion.EnlaceAdministrar,
                "Administrar el enlace de las sucursales con el central",
                ExigeAlcanceDeEmpresa: true,
                RolesSemilla: [RolAdministradorDeEmpresa]),
            new(
                PermisosDeSincronizacion.RevisionResolver,
                "Resolver los eventos en revisión del central",
                ExigeAlcanceDeEmpresa: true,
                RolesSemilla: [RolAdministradorDeEmpresa]),
            new(
                PermisosDeSincronizacion.VersionPublicar,
                "Publicar versiones del central a las sucursales",
                ExigeAlcanceDeEmpresa: true,
                RolesSemilla: [RolAdministradorDeEmpresa]),
            new(
                PermisosDeSincronizacion.EstadoConsultar,
                "Consultar el estado de sincronización de las sucursales",
                ExigeAlcanceDeEmpresa: true,
                RolesSemilla: [RolAdministradorDeEmpresa]),
        ]);
}
