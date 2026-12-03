namespace Plataforma.Compartido.Datos;

/// <summary>
/// Otra petición ya completó esta misma operación (el mismo documento) mientras esta trabajaba: esta debe abortar entera y repetirse desde su dueño externo, para que la
/// segunda vuelta encuentre lo ya hecho y responda lo mismo (o un conflicto). <see cref="ReintentoDeOperacion"/> la reconoce igual que un bloqueo mutuo, con el mismo tope.
/// Solo se lanza con la prueba de que el gemelo existe: una llave repetida cualquiera no es motivo de repetir.
/// </summary>
public sealed class OperacionGanadaPorOtraException : Exception
{
    public OperacionGanadaPorOtraException()
        : base("Otra petición completó esta misma operación; se repite desde su dueño.")
    {
    }

    public OperacionGanadaPorOtraException(string message)
        : base(message)
    {
    }

    public OperacionGanadaPorOtraException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public static bool Es(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        for (var actual = ex; actual is not null; actual = actual.InnerException)
        {
            if (actual is OperacionGanadaPorOtraException)
            {
                return true;
            }
        }

        return false;
    }
}
