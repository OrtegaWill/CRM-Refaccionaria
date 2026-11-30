using System.Text.RegularExpressions;

namespace Plataforma.Compartido.Modulos;

public sealed class DeclaracionModuloInvalidaException(IReadOnlyList<string> errores)
    : Exception("Declaración de módulos inválida: " + string.Join(" | ", errores))
{
    public IReadOnlyList<string> Errores { get; } = errores;
}

/// <summary>Valida las declaraciones y las ordena con las dependencias primero (arquitectura-modular §2 y §3).</summary>
public static partial class ValidadorModulos
{
    [GeneratedRegex("^[a-z][a-z0-9]{1,9}$")]
    private static partial Regex FormatoCodigo();

    [GeneratedRegex(@"^[a-z][a-z0-9]*(\.[a-z][a-z0-9-]*)+$")]
    private static partial Regex FormatoPermiso();

    /// <summary>
    /// Devuelve los módulos ordenados (dependencias antes que dependientes; empates por código).
    /// Lanza <see cref="DeclaracionModuloInvalidaException"/> si hay códigos mal formados o repetidos,
    /// dependencias ausentes o ciclos, o rutas y permisos mal declarados.
    /// </summary>
    public static IReadOnlyList<ModuloDeclaracion> Validar(IEnumerable<ModuloDeclaracion> modulos)
    {
        ArgumentNullException.ThrowIfNull(modulos);
        var lista = modulos.ToList();
        var errores = new List<string>();

        foreach (var m in lista)
        {
            ValidarModulo(m, errores);
        }

        foreach (var repetido in lista.GroupBy(m => m.Codigo).Where(g => g.Count() > 1))
        {
            errores.Add($"El código de módulo '{repetido.Key}' está declarado más de una vez.");
        }

        var codigos = lista.Select(m => m.Codigo).ToHashSet();
        foreach (var m in lista)
        {
            foreach (var dependencia in m.Dependencias)
            {
                if (dependencia == m.Codigo)
                {
                    errores.Add($"El módulo '{m.Codigo}' depende de sí mismo (ciclo).");
                }
                else if (!codigos.Contains(dependencia))
                {
                    errores.Add($"El módulo '{m.Codigo}' depende de '{dependencia}', que no está declarado.");
                }
            }
        }

        if (errores.Count > 0)
        {
            throw new DeclaracionModuloInvalidaException(errores);
        }

        return Ordenar(lista);
    }

    private static void ValidarModulo(ModuloDeclaracion m, List<string> errores)
    {
        if (string.IsNullOrEmpty(m.Codigo) || !FormatoCodigo().IsMatch(m.Codigo))
        {
            errores.Add($"El código '{m.Codigo}' no es válido: minúsculas y dígitos, de 2 a 10 caracteres, empieza con letra.");
        }

        foreach (var permiso in m.Permisos)
        {
            if (!FormatoPermiso().IsMatch(permiso) || !permiso.StartsWith(m.Codigo + ".", StringComparison.Ordinal))
            {
                errores.Add($"El permiso '{permiso}' del módulo '{m.Codigo}' debe tener la forma '{m.Codigo}.recurso.accion'.");
            }
        }

        foreach (var ruta in m.Rutas)
        {
            if (!ruta.Acceso.EsValido)
            {
                errores.Add($"La ruta {ruta.Metodo} {ruta.Patron} del módulo '{m.Codigo}' no declara permiso ni se marca sin sesión.");
            }
            else if (ruta.Acceso.Permiso is { } permiso && !m.Permisos.Contains(permiso))
            {
                errores.Add($"La ruta {ruta.Metodo} {ruta.Patron} usa el permiso '{permiso}', que el módulo '{m.Codigo}' no declara.");
            }
        }
    }

    private static List<ModuloDeclaracion> Ordenar(List<ModuloDeclaracion> lista)
    {
        var porCodigo = lista.ToDictionary(m => m.Codigo);
        var resultado = new List<ModuloDeclaracion>();
        var estado = new Dictionary<string, int>(); // 1 = en visita, 2 = terminado
        var camino = new Stack<string>();
        var errores = new List<string>();

        void Visitar(string codigo)
        {
            if (estado.GetValueOrDefault(codigo) == 2)
            {
                return;
            }

            if (estado.GetValueOrDefault(codigo) == 1)
            {
                var ciclo = camino.Reverse().SkipWhile(c => c != codigo).Append(codigo);
                errores.Add("Dependencia circular entre módulos (ciclo): " + string.Join(" -> ", ciclo));
                return;
            }

            estado[codigo] = 1;
            camino.Push(codigo);
            foreach (var dependencia in porCodigo[codigo].Dependencias.Order(StringComparer.Ordinal))
            {
                Visitar(dependencia);
            }

            camino.Pop();
            estado[codigo] = 2;
            resultado.Add(porCodigo[codigo]);
        }

        foreach (var codigo in porCodigo.Keys.Order(StringComparer.Ordinal))
        {
            Visitar(codigo);
        }

        if (errores.Count > 0)
        {
            throw new DeclaracionModuloInvalidaException(errores);
        }

        return resultado;
    }
}
