namespace Plataforma.Pruebas.Arquitectura.Reglas;

/// <summary>Un módulo del expediente: su código (ruta de la API), su nombre en los espacios de nombres y sus dependencias obligatorias directas.</summary>
public sealed record ModuloDef(string Codigo, string Nombre, IReadOnlyList<string> Dependencias);

/// <summary>
/// Grafo de dependencias obligatorias de <c>arquitectura-modular.md</c> §3, con los catorce módulos.
/// Las integraciones opcionales de §4 (por evento o por contrato con implementación ausente) no están aquí:
/// la iteración que introduzca una la agrega a esta tabla y lo avisa al coordinador.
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
        new("com", "Compras", ["ter", "inv"]),
        new("ven", "Ventas", ["ter", "cat"]),
        new("pos", "Caja", ["ven"]),
        new("fin", "Finanzas", ["ter"]),
        new("crm", "Crm", ["ter"]),
        new("rep", "Reportes", ["core"]),
        new("fis", "Fiscal", ["ven"]),
        new("aut", "Automotriz", ["cat", "ter"]),
        new("tal", "Taller", ["ter", "cat", "ven"]),
    ];

    public static ModuloDef PorNombre(string nombre) => Todos.Single(m => m.Nombre == nombre);

    /// <summary>Módulos de los que <paramref name="modulo"/> puede depender, directa o transitivamente.</summary>
    public static IReadOnlySet<string> Permitidos(ModuloDef modulo)
    {
        var resultado = new HashSet<string>();
        var pendientes = new Stack<string>(modulo.Dependencias);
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
