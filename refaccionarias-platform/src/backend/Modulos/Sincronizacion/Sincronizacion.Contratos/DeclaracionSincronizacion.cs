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

    /// <summary>Abrir y pedir el cierre de la emergencia; dar de alta la credencial de emergencia (SPEC-SYN-005 §9; DV2-09 = A; IT-609 D4). Alcance de sucursal.</summary>
    public const string EmergenciaActivar = "syn.emergencia.activar";

    /// <summary>Operar en emergencia con la credencial propia y la PC autorizada (SPEC-SYN-005 §9; DV2-06 = B). Alcance de sucursal.</summary>
    public const string EmergenciaOperar = "syn.emergencia.operar";

    /// <summary>Confirmar o rechazar en la sucursal una versión que espera confirmación (política de precios E7, DEC-286; IT-704). Local, sin alcance de empresa.</summary>
    public const string VersionConfirmar = "syn.version.confirmar";

    /// <summary>Ver los saltos de folios de una restauración y pedir su firma (DEC-346, DEC-348; IT-1324). Local, sin alcance de empresa.</summary>
    public const string SaltoDeFoliosSolicitar = "syn.salto_folios.solicitar";

    /// <summary>Firmar el salto de folios que pidió otra persona, antes de que se haga (BR-CORE-004; IT-1324). Local, sin alcance de empresa.</summary>
    public const string SaltoDeFoliosFirmar = "syn.salto_folios.firmar";
}

/// <summary>Declaración del módulo SYN: depende de CORE y declara el permiso de administrar PCs y los cuatro del central (SPEC-SYN-002 §10), con alcance de toda la empresa (DEC-099, punto 8).</summary>
public static class DeclaracionSincronizacion
{
    public const string Codigo = "syn";

    /// <summary>Nombre del rol semilla que trae el permiso (core/0003).</summary>
    public const string RolAdministradorDeEmpresa = "Administrador de empresa";

    /// <summary>Roles semilla de los permisos de emergencia (permisos.md, SC-036): Gerente de sucursal y Cajero, con alcance de sucursal.</summary>
    public const string RolGerenteDeSucursal = "Gerente de sucursal";

    public const string RolCajero = "Cajero";

    public const string RolSupervisor = "Supervisor";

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
            new(
                PermisosDeSincronizacion.EmergenciaActivar,
                "Abrir y cerrar el modo emergencia de la sucursal y dar de alta credenciales de emergencia",
                RolesSemilla: [RolAdministradorDeEmpresa, RolGerenteDeSucursal]),
            new(
                PermisosDeSincronizacion.EmergenciaOperar,
                "Operar en modo emergencia contra el central",
                RolesSemilla: [RolAdministradorDeEmpresa, RolCajero]),
            new(
                PermisosDeSincronizacion.VersionConfirmar,
                "Confirmar o rechazar en la sucursal una versión del central que espera confirmación",
                RolesSemilla: [RolAdministradorDeEmpresa, RolGerenteDeSucursal]),
            new(
                PermisosDeSincronizacion.SaltoDeFoliosSolicitar,
                "Ver los saltos de folios de una restauración y pedir su firma",
                RolesSemilla: [RolAdministradorDeEmpresa, RolGerenteDeSucursal, RolSupervisor]),
            new(
                PermisosDeSincronizacion.SaltoDeFoliosFirmar,
                "Firmar el salto de folios de una restauración que pidió otra persona",
                RolesSemilla: [RolAdministradorDeEmpresa, RolGerenteDeSucursal]),
        ]);
}
