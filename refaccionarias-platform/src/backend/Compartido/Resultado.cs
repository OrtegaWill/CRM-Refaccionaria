namespace Plataforma.Compartido;

/// <summary>Resultado de una operación sin valor: correcto o con un error de regla.</summary>
public class Resultado
{
    protected Resultado(ErrorRegla? error)
    {
        Error = error;
    }

    public ErrorRegla? Error { get; }

    public bool EsCorrecto => Error is null;

    public static Resultado Correcto() => new(null);

    public static Resultado Fallo(ErrorRegla error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Resultado(error);
    }

    public static Resultado<T> Correcto<T>(T valor) => new(valor, null);

    public static Resultado<T> Fallo<T>(ErrorRegla error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Resultado<T>(default, error);
    }
}

/// <summary>Resultado de una operación con valor.</summary>
public sealed class Resultado<T> : Resultado
{
    private readonly T? _valor;

    internal Resultado(T? valor, ErrorRegla? error)
        : base(error)
    {
        _valor = valor;
    }

    /// <summary>El valor; leerlo de un resultado fallido es un error de programación.</summary>
    public T Valor => EsCorrecto
        ? _valor!
        : throw new InvalidOperationException("Un resultado fallido no tiene valor.");
}
