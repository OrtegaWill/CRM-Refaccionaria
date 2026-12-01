using Plataforma.Compartido.Modulos;

namespace Plataforma.Sincronizacion.Contratos;

/// <summary>Permisos que declara SYN (SPEC-SYN-001 §5). Se registran en <c>core_permiso</c> al arrancar (hueco 5 de SC-010).</summary>
public static class PermisosDeSincronizacion
{
    public const string DispositivoAdministrar = "syn.dispositivo.administrar";
}

/// <summary>Declaración del módulo SYN: depende de CORE y declara el permiso de administrar PCs, que exige alcance de toda la empresa (DEC-099, punto 8).</summary>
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
        ]);
}
