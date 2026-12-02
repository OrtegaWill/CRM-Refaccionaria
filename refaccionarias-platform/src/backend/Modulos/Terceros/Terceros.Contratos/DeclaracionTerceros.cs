using Plataforma.Compartido.Modulos;

namespace Plataforma.Terceros.Contratos;

/// <summary>Permisos que declara TER (SPEC-TER-001 §5 y §5.1; DEC-115, DEC-116). Se registran en <c>core_permiso</c> al arrancar.</summary>
public static class PermisosDeTerceros
{
    /// <summary>Leer terceros, contactos, direcciones, unidades, clasificaciones y la vista única.</summary>
    public const string TerceroConsultar = "ter.tercero.consultar";
    public const string TerceroCrear = "ter.tercero.crear";
    public const string TerceroEditar = "ter.tercero.editar";
    public const string TerceroCondiciones = "ter.tercero.condiciones";

    /// <summary>Inactivar y reactivar un tercero (acción sensible, DEC-115 punto 1).</summary>
    public const string TerceroInactivar = "ter.tercero.inactivar";

    /// <summary>Bloquear y desbloquear un tercero para ventas o compras (acción sensible, DEC-115 punto 1).</summary>
    public const string TerceroBloquear = "ter.tercero.bloquear";
    public const string UnidadAdministrar = "ter.unidad.administrar";
}

/// <summary>Tipos de evento que publica TER en la misma transacción del cambio (regla dura 11).</summary>
public static class EventosDeTerceros
{
    public const string TerceroCreado = "ter.tercero.creado";
    public const string TerceroActualizado = "ter.tercero.actualizado";
    public const string UnidadPropietarioCambiado = "ter.unidad.propietario_cambiado";
}

/// <summary>
/// Declaración del módulo TER: depende de CORE y, solo por contrato, de CAT para validar la lista de precios de las condiciones de un
/// cliente (DEC-115 punto 3); sin CAT habilitado esa lista no se acepta. El rol semilla «Administrador de empresa» trae todos los permisos.
/// </summary>
public static class DeclaracionTerceros
{
    public const string Codigo = "ter";

    public const string RolAdministradorDeEmpresa = "Administrador de empresa";

    private static readonly string[] RolesSemilla = [RolAdministradorDeEmpresa];

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["core", "cat"],
        Permisos:
        [
            new(PermisosDeTerceros.TerceroConsultar, "Consultar terceros, contactos, direcciones y unidades", RolesSemilla: RolesSemilla),
            new(PermisosDeTerceros.TerceroCrear, "Dar de alta terceros y buscar duplicados", RolesSemilla: RolesSemilla),
            new(PermisosDeTerceros.TerceroEditar, "Editar terceros, roles, contactos y direcciones", RolesSemilla: RolesSemilla),
            new(PermisosDeTerceros.TerceroCondiciones, "Ver y editar las condiciones comerciales de un tercero", RolesSemilla: RolesSemilla),
            new(PermisosDeTerceros.TerceroInactivar, "Inactivar y reactivar terceros", RolesSemilla: RolesSemilla),
            new(PermisosDeTerceros.TerceroBloquear, "Bloquear y desbloquear terceros", RolesSemilla: RolesSemilla),
            new(PermisosDeTerceros.UnidadAdministrar, "Administrar las unidades de los clientes", RolesSemilla: RolesSemilla),
        ]);
}
