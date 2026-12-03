using Plataforma.Compartido.Modulos;

namespace Plataforma.Automotriz.Contratos;

/// <summary>
/// Permisos que declara AUT (SPEC-AUT-001 §5.1). Las lecturas de navegación, búsqueda y ficha usan <c>cat.producto.consultar</c> (CAT) y el vehículo de la unidad
/// usa <c>ter.unidad.administrar</c> (TER): no se declaran aquí.
/// </summary>
public static class PermisosDeAutomotriz
{
    public const string CatalogoImportar = "aut.catalogo.importar";
    public const string CompatibilidadRevisar = "aut.compatibilidad.revisar";

}

/// <summary>Tipos de evento que publica AUT en la misma transacción del cambio (regla dura 11; SPEC-AUT-001 §5.1). Cargar una versión publica uno por versión, no uno por fila.</summary>
public static class EventosDeAutomotriz
{
    public const string AplicacionRegistrada = "aut.aplicacion.registrada";
    public const string AplicacionActualizada = "aut.aplicacion.actualizada";
    public const string AplicacionRevisada = "aut.aplicacion.revisada";
    public const string ReferenciaCruzadaRegistrada = "aut.referencia_cruzada.registrada";
    public const string ReferenciaCruzadaActualizada = "aut.referencia_cruzada.actualizada";
    public const string VinculoRegistrado = "aut.vinculo.registrado";
    public const string VinculoActualizado = "aut.vinculo.actualizado";
    public const string NumeroAlternoRegistrado = "aut.numero_alterno.registrado";
    public const string NumeroAlternoActualizado = "aut.numero_alterno.actualizado";
    public const string VersionActivada = "aut.version.activada";
    public const string UnidadVehiculoActualizado = "aut.unidad_vehiculo.actualizado";
}

/// <summary>
/// Declaración del módulo AUT: extiende a CAT y a TER (arquitectura-modular §3); INV es una integración opcional (existencia en la ficha). Ningún otro módulo
/// general depende de AUT (VEN no lo conoce, SC-014). Sin rutas ni tablas todavía: las agregan las iteraciones de AUT dentro de su carpeta.
/// </summary>
public static class DeclaracionAutomotriz
{
    public const string Codigo = "aut";

    public const string RolAdministradorDeEmpresa = "Administrador de empresa";

    // Roles semilla de origen (permisos.md §3). «=0»: el rol lo trae con límite 0 (la matriz da «L» sin cifra; lo que exceda pide autorización).
    private const string Comprador = "Comprador";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: ["cat", "ter"],
        Permisos:
        [
            new(PermisosDeAutomotriz.CatalogoImportar, "Cargar, activar y descartar versiones del catálogo de compatibilidad", RolesSemilla: [RolAdministradorDeEmpresa]),
            new(PermisosDeAutomotriz.CompatibilidadRevisar, "Revisar aplicaciones y administrar referencias cruzadas, vínculos y números alternos", RolesSemilla: [RolAdministradorDeEmpresa, Comprador]),
        ]);
}

/// <summary>
/// Integraciones opcionales de AUT y qué pasa si el módulo que las implementa no está o está deshabilitado (arquitectura-modular §4, columna «Si falta»).
/// La clave es el código del módulo; el valor, lo que AUT hace.
/// </summary>
public static class IntegracionesOpcionalesDeAutomotriz
{
    public static IReadOnlyDictionary<string, string> SiFalta { get; } = new Dictionary<string, string>
    {
        ["inv"] = "La ficha y la búsqueda no muestran existencia: el campo se omite, no viene en null, y la acción de la ficha es cotizar.",
    };
}
