namespace Plataforma.Fiscal.Aplicacion.Proveedores;

/// <summary>
/// Candado 2 del simulador (SPEC-FIS-001 §6.1 punto 8): fuera de los entornos de desarrollo y pruebas no puede haber registrado ningún <see cref="IProveedorTimbrado"/> que se declare
/// de desarrollo. Sin ningún adaptador el servidor sí arranca: facturar responde <c>fis.proveedor.no_configurado</c>. Un entorno que no se reconoce como de desarrollo se trata como
/// producción, así que el error siempre cierra y no abre.
/// </summary>
public static class VerificacionDeProveedores
{
    /// <summary>Nombre del entorno de las pruebas de integración (el mismo del anfitrión).</summary>
    public const string EntornoDePruebas = "Pruebas";

    public const string EntornoDeDesarrollo = "Development";

    public static bool EsEntornoDeDesarrollo(string? nombreDelEntorno) =>
        string.Equals(nombreDelEntorno, EntornoDeDesarrollo, StringComparison.OrdinalIgnoreCase)
        || string.Equals(nombreDelEntorno, EntornoDePruebas, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<string> Problemas(IEnumerable<IProveedorTimbrado> proveedores, string? nombreDelEntorno)
    {
        ArgumentNullException.ThrowIfNull(proveedores);
        if (EsEntornoDeDesarrollo(nombreDelEntorno))
        {
            return [];
        }

        return
        [
            .. proveedores
                .Where(p => p.EsDeDesarrollo)
                .Select(p => $"El proveedor de timbrado «{p.Clave}» ({p.GetType().Name}) es solo de desarrollo y no puede usarse en el entorno '{nombreDelEntorno}' (SPEC-FIS-001 §6.1 punto 8)."),
        ];
    }
}
