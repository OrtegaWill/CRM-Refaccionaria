using System.Reflection;

namespace Plataforma.Pruebas.Arquitectura.Reglas;

/// <summary>
/// Obtiene solo el código real que las reglas deben vigilar, sin listas a mano: todos los ensamblados
/// <c>Plataforma.*</c> (menos los de pruebas) que están junto a la prueba, y los proyectos de módulo que existen
/// en <c>src/backend/Modulos</c>. Un proyecto de módulo que no llega a las pruebas se detecta como "no vigilado".
/// </summary>
public static class CodigoDescubierto
{
    private static readonly string[] Capas = ["Contratos", "Dominio", "Aplicacion", "Infraestructura", "Api"];

    public static IReadOnlyList<Assembly> Ensamblados { get; } = Cargar();

    private static List<Assembly> Cargar()
    {
        var lista = new List<Assembly>();
        foreach (var dll in Directory.EnumerateFiles(AppContext.BaseDirectory, "Plataforma.*.dll"))
        {
            var nombre = Path.GetFileNameWithoutExtension(dll);
            if (nombre.StartsWith("Plataforma.Pruebas.", StringComparison.Ordinal))
            {
                continue;
            }

            lista.Add(Assembly.LoadFrom(dll));
        }

        return lista;
    }

    /// <summary>Nombres de ensamblado (por el nombre del .csproj) de todos los proyectos bajo <c>Modulos</c>.</summary>
    public static IReadOnlyList<string> ProyectosDeModulo()
    {
        var carpeta = Path.Combine(ReglasArquitectura.RaizDePlataforma(), "src", "backend", "Modulos");
        return [.. Directory.EnumerateFiles(carpeta, "*.csproj", SearchOption.AllDirectories)
            .Select(f => Path.GetFileNameWithoutExtension(f)!)];
    }

    /// <summary>Proyectos de módulo que no están entre los ensamblados cargados por las pruebas.</summary>
    public static IReadOnlyList<string> NoVigilados(IEnumerable<string> proyectos, IEnumerable<string> cargados)
    {
        var presentes = cargados.ToHashSet(StringComparer.Ordinal);
        return [.. proyectos.Where(p => !presentes.Contains(p))];
    }

    /// <summary>Proyectos de módulo cuyo nombre no es <c>Plataforma.{Modulo}.{Capa}</c> con un módulo de la tabla y una capa conocida.</summary>
    public static IReadOnlyList<string> FueraDeConvencion(IEnumerable<string> proyectos)
    {
        var nombres = TablaDeModulos.Todos.Select(m => m.Nombre).ToHashSet(StringComparer.Ordinal);
        var malos = new List<string>();
        foreach (var proyecto in proyectos)
        {
            var partes = proyecto.Split('.');
            if (partes.Length != 3 || partes[0] != "Plataforma" || !nombres.Contains(partes[1]) || !Capas.Contains(partes[2]))
            {
                malos.Add(proyecto);
            }
        }

        return malos;
    }
}
