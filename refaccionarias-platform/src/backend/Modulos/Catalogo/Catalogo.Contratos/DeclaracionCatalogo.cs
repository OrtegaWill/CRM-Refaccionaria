using Plataforma.Compartido.Modulos;

namespace Plataforma.Catalogo.Contratos;

/// <summary>Permisos que declara CAT (SPEC-CAT-001 §5 y §5.1; DEC-115). Se registran en <c>core_permiso</c> al arrancar.</summary>
public static class PermisosDeCatalogo
{
    public const string ProductoConsultar = "cat.producto.consultar";
    public const string ProductoAdministrar = "cat.producto.administrar";
    public const string PrecioConsultar = "cat.precio.consultar";
    public const string PrecioAdministrar = "cat.precio.administrar";

    /// <summary>Ver y escribir el costo de referencia, ver el margen mínimo y los avisos que revelan el costo (SPEC-CAT-001 §9). Cambiar el margen exige además <see cref="PrecioAdministrar"/> (DEC-209).</summary>
    public const string CostoConsultar = "cat.costo.consultar";

    /// <summary>Resolver la autorización de un precio por debajo del costo (DEC-116 punto 3, BR-CORE-004).</summary>
    public const string PrecioAutorizar = "cat.precio.autorizar";

    /// <summary>Dar de alta en mostrador, con su precio, una pieza que queda «por revisar» (SPEC-CAT-003 §9). No da administrar el catálogo ni los precios.</summary>
    public const string ProductoAltaUrgente = "cat.producto.alta_urgente";

    /// <summary>Poner o cancelar el precio de su sucursal dentro de la política de la empresa (SPEC-CAT-002 §5 y §9). Alcance de sucursal: la política la fija <see cref="PrecioAdministrar"/>.</summary>
    public const string PrecioSucursalAdministrar = "cat.precio_sucursal.administrar";
}

/// <summary>Tipos de evento que publica CAT en la misma transacción del cambio (regla dura 11).</summary>
public static class EventosDeCatalogo
{
    public const string ConceptoCreado = "cat.concepto.creado";
    public const string ConceptoActualizado = "cat.concepto.actualizado";
    public const string PrecioCambiado = "cat.precio.cambiado";

    /// <summary>Alta o cancelación de un precio de sucursal (SPEC-CAT-002 §5).</summary>
    public const string PrecioSucursalCambiado = "cat.precio_sucursal.cambiado";
}

/// <summary>Declaración del módulo CAT: depende de CORE y declara sus permisos. El rol semilla «Administrador de empresa» los trae todos. Administrar el catálogo y los precios, y autorizar un precio bajo el costo, afectan a todas las sucursales: exigen alcance de empresa (DEC-099 punto 8).</summary>
public static class DeclaracionCatalogo
{
    public const string Codigo = "cat";

    /// <summary>Nombre del rol semilla que trae los permisos (core/0003).</summary>
    public const string RolAdministradorDeEmpresa = "Administrador de empresa";

    // Roles semilla de origen (permisos.md §3). «=0»: el rol lo trae con límite 0 (la matriz da «L» sin cifra; lo que exceda pide autorización).
    private const string Gerente = "Gerente de sucursal";
    private const string Supervisor = "Supervisor";
    private const string Vendedor = "Vendedor";
    private const string Cajero = "Cajero";
    private const string Almacenista = "Almacenista";
    private const string Comprador = "Comprador";
    private const string Administrativo = "Administrativo";
    private const string Direccion = "Dirección (consulta)";
    private const string Asesor = "Asesor de servicio";
    private const string Jefe = "Jefe de taller";
    private const string Mecanico = "Mecánico";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["core"],
        Permisos:
        [
            new(PermisosDeCatalogo.ProductoConsultar, "Consultar el catálogo de conceptos y sus clasificaciones", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Cajero, Almacenista, Comprador, Administrativo, Direccion, Asesor, Jefe, Mecanico]),
            new(PermisosDeCatalogo.ProductoAdministrar, "Administrar conceptos, clasificaciones e importaciones del catálogo", ExigeAlcanceDeEmpresa: true, RolesSemilla: [RolAdministradorDeEmpresa, Comprador]),
            new(PermisosDeCatalogo.PrecioConsultar, "Consultar listas de precios y precios", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Cajero]),
            new(PermisosDeCatalogo.PrecioAdministrar, "Administrar listas de precios y precios", ExigeAlcanceDeEmpresa: true, RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeCatalogo.CostoConsultar, "Consultar y escribir el costo de referencia y consultar el margen mínimo", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Comprador, Administrativo, Direccion]),
            new(PermisosDeCatalogo.PrecioAutorizar, "Autorizar un precio por debajo del costo", ExigeAlcanceDeEmpresa: true, RolesSemilla: [RolAdministradorDeEmpresa]),
            // SPEC-CAT-003 §9: todos los roles de la sucursal; «Dirección (consulta)» no, porque solo consulta.
            new(PermisosDeCatalogo.ProductoAltaUrgente, "Dar de alta en mostrador una pieza que queda por revisar", RolesSemilla: [RolAdministradorDeEmpresa, Gerente, Supervisor, Vendedor, Cajero, Almacenista, Comprador, Administrativo, Asesor, Jefe, Mecanico]),
            // permisos.md §3.2 y SC-036: el Gerente de sucursal. El Administrador de empresa lo trae porque el rol semilla conserva todos los permisos de CAT (la matriz es
            // un mínimo para él, AC-IT053-5); que lo use en la operación sigue pendiente de dato.
            new(PermisosDeCatalogo.PrecioSucursalAdministrar, "Poner o cancelar el precio de su sucursal dentro de la política de la empresa", RolesSemilla: [RolAdministradorDeEmpresa, Gerente]),
        ]);
}
