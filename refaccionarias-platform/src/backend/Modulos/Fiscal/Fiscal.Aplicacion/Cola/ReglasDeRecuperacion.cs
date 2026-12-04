namespace Plataforma.Fiscal.Aplicacion.Cola;

/// <summary>
/// Reglas puras de la recuperación (SPEC-FIS-001 §6.1 punto 8, «Resolver porConfirmar sin timbrar dos veces»). A las 70 horas de <c>fecha</c> los mismos bytes ya no sirven y solo se vuelve a
/// armar si consta que no se timbró: todos los envíos de ese XML fueron <c>NoEnviado</c> o <c>NoDisponible</c>, o la búsqueda contestó <c>NoExiste</c> dos veces con 10 minutos o más entre una y
/// otra y después del último envío. Un solo <c>NoSeSabe</c> posterior reinicia la cuenta.
/// </summary>
public static class ReglasDeRecuperacion
{
    /// <summary>Desde <c>fecha</c>: el proveedor rechaza a las 72 horas; se vuelve a armar a las 70.</summary>
    public static readonly TimeSpan VidaDeLosMismosBytes = TimeSpan.FromHours(70);

    /// <summary>Mínimo entre dos búsquedas que contestan <c>NoExiste</c> para que cuenten como prueba.</summary>
    public static readonly TimeSpan EntreBusquedas = TimeSpan.FromMinutes(10);

    /// <summary>Resultados de envío que prueban que la petición no se procesó.</summary>
    public static readonly IReadOnlyList<string> SinSalir = ["noEnviado", "noDisponible"];

    /// <summary>La <c>fecha</c> del comprobante es la hora local del lugar de expedición; aquí se vuelve un instante.</summary>
    public static DateTimeOffset Instante(DateTime fechaLocal, string zona)
    {
        var sinZona = DateTime.SpecifyKind(fechaLocal, DateTimeKind.Unspecified);
        return new DateTimeOffset(sinZona, Zona(zona).GetUtcOffset(sinZona));
    }

    /// <summary>La fecha local de expedición, al segundo, como la arma la solicitud.</summary>
    public static DateTime FechaLocal(DateTimeOffset ahora, string zona)
    {
        var local = TimeZoneInfo.ConvertTime(ahora, Zona(zona)).DateTime;
        return new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, local.Second, DateTimeKind.Unspecified);
    }

    /// <summary>Igual en Linux y en Windows (NFR-COM-02): Windows sin ICU no resuelve los identificadores IANA por sí solo.</summary>
    private static TimeZoneInfo Zona(string zona) =>
        Plataforma.Compartido.ZonasHorarias.Buscar(zona) ?? throw new TimeZoneNotFoundException($"Zona horaria desconocida: {zona}");

    public static bool VencidoParaLosMismosBytes(DateTime fechaLocal, string zona, DateTimeOffset ahora) => ahora - Instante(fechaLocal, zona) >= VidaDeLosMismosBytes;

    /// <param name="envios">Envíos de ese XML (tomas registradas).</param>
    /// <param name="sinSalir">De ellos, los que terminaron en <c>NoEnviado</c> o <c>NoDisponible</c>. Un envío sin resultado (corte) o con otro resultado deja la prueba incompleta.</param>
    public static bool ConstaQueNoSeEnvio(long envios, long sinSalir) => envios == sinSalir;

    /// <summary>La cuenta tras una búsqueda que contestó <c>NoExiste</c>.</summary>
    public static (int Veces, DateTimeOffset Desde) TrasNoExiste(int veces, DateTimeOffset? desde, DateTimeOffset ahora)
    {
        if (veces <= 0 || desde is null)
        {
            return (1, ahora);
        }

        return ahora - desde.Value >= EntreBusquedas ? (2, desde.Value) : (veces, desde.Value);
    }

    public static bool ConstaPorBusqueda(int veces) => veces >= 2;
}

/// <summary>
/// El arranque del proceso, para la revisión de lo pendiente (punto 8, «Después de un corte»): toda entrada <c>pendiente</c> anterior al arranque se busca por referencia antes de enviarse, si el
/// proveedor lo admite. Cubre una base restaurada de un respaldo en el que aún no constaba el timbre. Es único por proceso.
/// </summary>
public sealed class ArranqueDeLaCola
{
    private readonly Plataforma.Compartido.IReloj _reloj;
    private int _revisado;

    public ArranqueDeLaCola(Plataforma.Compartido.IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        _reloj = reloj;
        Instante = Utiles.Truncar(reloj.Ahora);
    }

    public DateTimeOffset Instante { get; private set; }

    /// <summary>Verdadero solo para quien toma la revisión; la revisión ocurre una vez por arranque.</summary>
    public bool TomarRevision() => Interlocked.Exchange(ref _revisado, 1) == 0;

    /// <summary>Lo mismo que un arranque nuevo del proceso (las pruebas lo usan para simular el reinicio).</summary>
    public void Reiniciar()
    {
        Instante = Utiles.Truncar(_reloj.Ahora);
        Volatile.Write(ref _revisado, 0);
    }
}
