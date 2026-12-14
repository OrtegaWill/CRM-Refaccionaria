namespace Plataforma.Pruebas.Arquitectura.Reglas;

/// <summary>
/// Un módulo del expediente: su código (ruta de la API), su nombre en los espacios de nombres, sus dependencias obligatorias directas y sus integraciones
/// opcionales directas (arquitectura-modular §4: un contrato cuyo módulo puede estar ausente o deshabilitado; la columna «Si falta» dice qué pasa).
/// </summary>
public sealed record ModuloDef(string Codigo, string Nombre, IReadOnlyList<string> Dependencias, IReadOnlyList<string>? Opcionales = null)
{
    public IReadOnlyList<string> IntegracionesOpcionales => Opcionales ?? [];
}

/// <summary>
/// Grafo de dependencias obligatorias de <c>arquitectura-modular.md</c> §3, con los catorce módulos.
/// Las integraciones opcionales de §4 por contrato en proceso (implementación ausente o módulo deshabilitado) van en la columna <c>Opcionales</c>; las que son
/// solo por evento (CRM, SYN, REP) no referencian código y no están. La iteración que introduzca una la agrega aquí y lo avisa al coordinador.
/// </summary>
public static class TablaDeModulos
{
    public static IReadOnlyList<ModuloDef> Todos { get; } =
    [
        new("core", "Core", []),
        new("syn", "Sincronizacion", ["core"]),
        new("ter", "Terceros", ["core", "cat"]),
        new("cat", "Catalogo", ["core"]),
        new("inv", "Inventarios", ["cat"]),
        new("com", "Compras", ["ter", "inv"], ["fin"]),
        new("ven", "Ventas", ["ter", "cat"], ["inv", "fin"]),
        new("pos", "Caja", ["ven"], ["fin"]),
        new("fin", "Finanzas", ["ter"]),
        new("crm", "Crm", ["ter"]),
        new("rep", "Reportes", ["core"], ["ven", "inv", "pos", "fin", "cat", "com", "ter", "tal"]),
        new("fis", "Fiscal", ["ven"]),
        new("aut", "Automotriz", ["cat", "ter"], ["inv"]),
        new("tal", "Taller", ["ter", "cat", "ven"], ["inv", "aut"]),
    ];

    public static ModuloDef PorNombre(string nombre) => Todos.Single(m => m.Nombre == nombre);

    /// <summary>
    /// Módulos de los que <paramref name="modulo"/> puede depender: sus dependencias obligatorias y sus integraciones opcionales directas, y de cada uno
    /// lo que ese módulo requiere de forma obligatoria (transitivamente). Las opcionales de un módulo opcional no se siguen.
    /// </summary>
    public static IReadOnlySet<string> Permitidos(ModuloDef modulo)
    {
        var resultado = new HashSet<string>();
        var pendientes = new Stack<string>([.. modulo.Dependencias, .. modulo.IntegracionesOpcionales]);
        while (pendientes.Count > 0)
        {
            var codigo = pendientes.Pop();
            if (resultado.Add(codigo))
            {
                foreach (var siguiente in Todos.Single(m => m.Codigo == codigo).Dependencias)
                {
                    pendientes.Push(siguiente);
                }
            }
        }

        return resultado;
    }
}
