using Microsoft.Extensions.Logging;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>Una línea de registro tal como la vio el proveedor: categoría, nivel, mensaje, propiedades y ámbitos abiertos.</summary>
public sealed record LineaRegistro(
    string Categoria,
    LogLevel Nivel,
    string Mensaje,
    IReadOnlyDictionary<string, object?> Propiedades,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Ambitos,
    Exception? Excepcion = null)
{
    /// <summary>Correlación que lleva la línea, por ámbito o por propiedad propia; null si no lleva.</summary>
    public string? Correlacion =>
        Ambitos.Select(a => a.GetValueOrDefault("Correlacion")).FirstOrDefault(v => v is not null) as string
        ?? Propiedades.GetValueOrDefault("Correlacion") as string;
}

/// <summary>Proveedor de registro que guarda en memoria todo lo que el anfitrión registra, para leerlo en las pruebas.</summary>
public sealed class ProveedorRegistroCapturado : ILoggerProvider, ISupportExternalScope
{
    private readonly List<LineaRegistro> _lineas = [];
    private IExternalScopeProvider _ambitos = new LoggerExternalScopeProvider();

    public IReadOnlyList<LineaRegistro> Lineas
    {
        get
        {
            lock (_lineas)
            {
                return [.. _lineas];
            }
        }
    }

    public void Limpiar()
    {
        lock (_lineas)
        {
            _lineas.Clear();
        }
    }

    public ILogger CreateLogger(string categoryName) => new Registrador(this, categoryName);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _ambitos = scopeProvider;

    public void Dispose()
    {
    }

    private static Dictionary<string, object?> Pares(object? estado)
    {
        var resultado = new Dictionary<string, object?>();
        if (estado is IEnumerable<KeyValuePair<string, object?>> pares)
        {
            foreach (var par in pares)
            {
                resultado[par.Key] = par.Value;
            }
        }

        return resultado;
    }

    private sealed class Registrador(ProveedorRegistroCapturado dueno, string categoria) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => dueno._ambitos.Push(state);

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var ambitos = new List<IReadOnlyDictionary<string, object?>>();
            dueno._ambitos.ForEachScope((ambito, lista) => lista.Add(Pares(ambito)), ambitos);
            var linea = new LineaRegistro(categoria, logLevel, formatter(state, exception), Pares(state), ambitos, exception);
            lock (dueno._lineas)
            {
                dueno._lineas.Add(linea);
            }
        }
    }
}
