using TimeZoneConverter;

namespace Plataforma.Compartido;

/// <summary>
/// Resuelve una zona horaria por su identificador IANA (<c>America/Mexico_City</c>) igual en Linux y en Windows (NFR-COM-02). El sistema
/// la resuelve en Linux con la base de zonas del sistema, y en Windows solo si el tiempo de ejecución tiene ICU; el servidor corre con
/// globalización invariante (sin ICU), así que en Windows el sistema no conoce los identificadores IANA y se recurre a la tabla
/// incorporada de TimeZoneConverter, que los traduce a las zonas de Windows. La zona horaria real de la sucursal depende de esto.
/// </summary>
public static class ZonasHorarias
{
    /// <returns>La zona, o nulo si el identificador no existe.</returns>
    public static TimeZoneInfo? Buscar(string identificador) => Buscar(identificador, BuscarEnElSistema);

    /// <summary>Como <see cref="Buscar(string)"/>, con quien busca en el sistema (las pruebas simulan el Windows sin ICU con uno que no encuentra nada).</summary>
    public static TimeZoneInfo? Buscar(string identificador, Func<string, TimeZoneInfo?> sistema)
    {
        ArgumentNullException.ThrowIfNull(identificador);
        ArgumentNullException.ThrowIfNull(sistema);
        if (string.IsNullOrWhiteSpace(identificador))
        {
            return null;
        }

        if (sistema(identificador) is { } delSistema)
        {
            return delSistema;
        }

        return TZConvert.TryGetTimeZoneInfo(identificador, out var incorporada) ? incorporada : null;
    }

    private static TimeZoneInfo? BuscarEnElSistema(string identificador)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(identificador);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return null;
        }
    }
}
