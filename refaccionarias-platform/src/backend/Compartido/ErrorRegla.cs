namespace Plataforma.Compartido;

/// <summary>Un campo concreto que incumple una regla.</summary>
public sealed record DetalleError(string Campo, string Mensaje);

/// <summary>
/// Error de una operación. <see cref="Codigo"/> es el identificador de la regla de negocio
/// (por ejemplo BR-TAL-008) cuando aplica, para que la respuesta sea trazable al expediente.
/// </summary>
public sealed record ErrorRegla
{
    public ErrorRegla(string codigo, string mensaje, IReadOnlyList<DetalleError>? detalle = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codigo);
        ArgumentException.ThrowIfNullOrWhiteSpace(mensaje);
        Codigo = codigo;
        Mensaje = mensaje;
        Detalle = detalle ?? [];
    }

    public string Codigo { get; }

    public string Mensaje { get; }

    public IReadOnlyList<DetalleError> Detalle { get; }

    /// <summary>Campos extra que la respuesta lleva al nivel del error (por ejemplo, <c>coincidencias</c> o <c>existente</c>).</summary>
    public IReadOnlyDictionary<string, object?>? Datos { get; init; }
}
