using Plataforma.Compartido.Modulos;

namespace Plataforma.Terceros.Contratos;

/// <summary>Permisos que declara TER (SPEC-TER-001 §5 y §5.1; DEC-115, DEC-116). Se registran en <c>core_permiso</c> al arrancar.</summary>
public static class PermisosDeTerceros
{
    /// <summary>Leer terceros, contactos, direcciones, unidades, clasificaciones y la vista única.</summary>
    public const string TerceroConsultar = "ter.tercero.consultar";
    public const string TerceroCrear = "ter.tercero.crear";
    public const string TerceroEditar = "ter.tercero.editar";
    /// <summary>Permiso limitado (DEC-219 H-29 A, provisional): crear, editar y dar de baja solo contactos y direcciones de un tercero.</summary>
    public const string TerceroEditarContacto = "ter.tercero.editar_contacto";
    public const string TerceroCondiciones = "ter.tercero.condiciones";

    /// <summary>Inactivar y reactivar un tercero (acción sensible, DEC-115 punto 1).</summary>
    public const string TerceroInactivar = "ter.tercero.inactivar";

    /// <summary>Bloquear y desbloquear un tercero para ventas o compras (acción sensible, DEC-115 punto 1).</summary>
    public const string TerceroBloquear = "ter.tercero.bloquear";
    public const string UnidadAdministrar = "ter.unidad.administrar";

    /// <summary>Importar clientes y proveedores (SPEC-TER-001 §14.3).</summary>
    public const string TerceroImportar = "ter.tercero.importar";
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

    // Roles semilla de origen (permisos.md §3). «=0»: el rol lo trae con límite 0 (la matriz da «L» sin cifra; lo que exceda pide autorización).
    private const string Gerente = "Gerente de sucursal";
    private const string Direccion = "Dirección (consulta)";
    private const string Cajero = "Cajero";
    private const string Supervisor = "Supervisor";
    private const string Vendedor = "Vendedor";
    private const string Comprador = "Comprador";
    private const string Administrativo = "Administrativo";
    private const string Asesor = "Asesor de servicio";
    private const string Jefe = "Jefe de taller";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["core", "cat"],
        Permisos:
        [
            new(PermisosDeTerceros.TerceroConsultar, "Consultar terceros, contactos, direcciones y unidades", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Cajero, Comprador, Administrativo, Direccion, Asesor, Jefe]),
            new(PermisosDeTerceros.TerceroCrear, "Dar de alta terceros y buscar duplicados", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Comprador, Administrativo, Asesor]),
            new(PermisosDeTerceros.TerceroEditar, "Editar terceros, roles, contactos y direcciones", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Administrativo]),
            new(PermisosDeTerceros.TerceroEditarContacto, "Editar solo los contactos y direcciones de un tercero", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Comprador, Administrativo, Asesor]),
            new(PermisosDeTerceros.TerceroCondiciones, "Ver y editar las condiciones comerciales de un tercero", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Administrativo]),
            new(PermisosDeTerceros.TerceroInactivar, "Inactivar y reactivar terceros", RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeTerceros.TerceroBloquear, "Bloquear y desbloquear terceros", RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeTerceros.UnidadAdministrar, "Administrar las unidades de los clientes", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Asesor, Jefe]),
            new(PermisosDeTerceros.TerceroImportar, "Importar clientes y proveedores", ExigeAlcanceDeEmpresa: true, RolesSemilla: [RolAdministradorDeEmpresa]),
        ]);
}
