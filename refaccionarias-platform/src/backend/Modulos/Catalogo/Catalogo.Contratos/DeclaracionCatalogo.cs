using Plataforma.Compartido.Modulos;

namespace Plataforma.Catalogo.Contratos;

/// <summary>Permisos que declara CAT (SPEC-CAT-001 §5 y §5.1; DEC-115). Se registran en <c>core_permiso</c> al arrancar.</summary>
public static class PermisosDeCatalogo
{
    public const string ProductoConsultar = "cat.producto.consultar";
    public const string ProductoAdministrar = "cat.producto.administrar";
    public const string PrecioConsultar = "cat.precio.consultar";
    public const string PrecioAdministrar = "cat.precio.administrar";

    /// <summary>Ver y escribir el costo de referencia, el margen mínimo y los avisos que revelan el costo (SPEC-CAT-001 §9).</summary>
    public const string CostoConsultar = "cat.costo.consultar";

    /// <summary>Resolver la autorización de un precio por debajo del costo (DEC-116 punto 3, BR-CORE-004).</summary>
    public const string PrecioAutorizar = "cat.precio.autorizar";
}

/// <summary>Tipos de evento que publica CAT en la misma transacción del cambio (regla dura 11).</summary>
public static class EventosDeCatalogo
{
    public const string ConceptoCreado = "cat.concepto.creado";
    public const string ConceptoActualizado = "cat.concepto.actualizado";
    public const string PrecioCambiado = "cat.precio.cambiado";
}

/// <summary>Declaración del módulo CAT: depende de CORE y declara sus permisos. El rol semilla «Administrador de empresa» los trae todos. Administrar el catálogo y los precios, y autorizar un precio bajo el costo, afectan a todas las sucursales: exigen alcance de empresa (DEC-099 punto 8).</summary>
public static class DeclaracionCatalogo
{
    public const string Codigo = "cat";

    /// <summary>Nombre del rol semilla que trae los permisos (core/0003).</summary>
    public const string RolAdministradorDeEmpresa = "Administrador de empresa";

    private static readonly string[] RolesSemilla = [RolAdministradorDeEmpresa];

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["core"],
        Permisos:
        [
            new(PermisosDeCatalogo.ProductoConsultar, "Consultar el catálogo de conceptos y sus clasificaciones", RolesSemilla: RolesSemilla),
            new(PermisosDeCatalogo.ProductoAdministrar, "Administrar conceptos, clasificaciones e importaciones del catálogo", ExigeAlcanceDeEmpresa: true, RolesSemilla: RolesSemilla),
            new(PermisosDeCatalogo.PrecioConsultar, "Consultar listas de precios y precios", RolesSemilla: RolesSemilla),
            new(PermisosDeCatalogo.PrecioAdministrar, "Administrar listas de precios y precios", ExigeAlcanceDeEmpresa: true, RolesSemilla: RolesSemilla),
            new(PermisosDeCatalogo.CostoConsultar, "Consultar y escribir el costo de referencia y el margen mínimo", RolesSemilla: RolesSemilla),
            new(PermisosDeCatalogo.PrecioAutorizar, "Autorizar un precio por debajo del costo", ExigeAlcanceDeEmpresa: true, RolesSemilla: RolesSemilla),
        ]);
}
