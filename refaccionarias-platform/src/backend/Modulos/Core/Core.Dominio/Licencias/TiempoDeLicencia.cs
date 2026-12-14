namespace Plataforma.Core.Dominio.Licencias;

/// <summary>Umbrales técnicos del reloj (§9.3). Son parámetros: el código no pone valores.</summary>
/// <param name="ToleranciaDeAtraso">Cuánto puede ir el reloj por debajo de la mayor hora vista sin que se avise.</param>
/// <param name="MargenDeSalto">Días que se suman a los operados para decidir si un salto hacia adelante es creíble.</param>
/// <param name="Zona">Zona del negocio, para pasar una hora a la fecha con la que se comparan <c>desde</c> y <c>hasta</c>.</param>
public sealed record UmbralesDelReloj(TimeSpan ToleranciaDeAtraso, int MargenDeSalto, TimeZoneInfo Zona);

/// <summary>Cómo se vio el reloj en una lectura.</summary>
public enum LecturaDelReloj
{
    Normal,

    /// <summary>Por debajo de la mayor hora vista más la tolerancia: se usa la mayor vista y se avisa.</summary>
    Atrasado,

    /// <summary>Salta más de lo creíble desde la última hora confiable: no vence nada por ella, no se guarda y se avisa.</summary>
    Dudoso,
}

/// <summary>
/// El tiempo de la licencia (<c>core_licencia_tiempo</c>, §5.4 y §9.3): la última hora confiable (la firmada en la licencia o la del
/// central), la mayor hora vista, los días que de verdad operó desde la confiable, la última lectura del reloj (para contar esos días)
/// y la marca de reloj dudoso. Inmutable: cada operación devuelve el estado nuevo, que guarda quien llama.
/// <see cref="OperadoMonotonico"/> acumula el tiempo que el servidor estuvo encendido según un contador que no depende del reloj
/// (IT-599, D3): con el reloj fijado en el mismo día, los días operados siguen avanzando.
/// </summary>
public sealed record TiempoDeLicencia(
    DateTimeOffset? UltimaHoraConfiable,
    DateTimeOffset? MayorHoraVista,
    int DiasOperados,
    DateTimeOffset? UltimaLectura,
    bool RelojDudoso,
    TimeSpan OperadoMonotonico = default)
{
    public static readonly TiempoDeLicencia Inicial = new(null, null, 0, null, false);

    /// <summary>Días operados desde la última hora confiable: el mayor entre los cruces de día y las horas monotónicas entre 24 (D3).</summary>
    public int DiasEfectivos => Math.Max(DiasOperados, (int)Math.Floor(OperadoMonotonico.TotalHours / 24));

    /// <summary>
    /// Registra una hora confiable (la de emisión de una licencia o la del central). Si es más nueva que la anterior, los días operados
    /// vuelven a 0. Una hora confiable anterior a la que ya se tiene no cambia nada.
    /// </summary>
    public TiempoDeLicencia ConHoraConfiable(DateTimeOffset hora)
    {
        if (UltimaHoraConfiable is { } actual && hora <= actual)
        {
            return this;
        }

        return this with
        {
            UltimaHoraConfiable = hora,
            DiasOperados = 0,
            OperadoMonotonico = TimeSpan.Zero,
            MayorHoraVista = MayorHoraVista is { } mayor && mayor > hora ? mayor : hora,
            RelojDudoso = false,
        };
    }

    /// <summary>
    /// Lee el reloj del servidor. Cuenta un día operado cada vez que la lectura cruza a un día nuevo respecto de la anterior (aunque el
    /// reloj esté atrasado, el servidor sí operó), salvo el salto que vuelve dudoso al reloj. La mayor hora vista solo sube con una lectura que no es dudosa.
    /// </summary>
    public (TiempoDeLicencia Tiempo, LecturaDelReloj Lectura) Leer(DateTimeOffset reloj, UmbralesDelReloj umbrales) =>
        Leer(reloj, TimeSpan.Zero, umbrales);

    /// <summary>
    /// Como <see cref="Leer(DateTimeOffset, UmbralesDelReloj)"/>, sumando además <paramref name="transcurrido"/>: lo que avanzó el contador monotónico desde
    /// la lectura anterior (cero tras reiniciar el servidor: el tiempo apagado no es operación). Un valor negativo cuenta como cero.
    /// </summary>
    public (TiempoDeLicencia Tiempo, LecturaDelReloj Lectura) Leer(DateTimeOffset reloj, TimeSpan transcurrido, UmbralesDelReloj umbrales)
    {
        ArgumentNullException.ThrowIfNull(umbrales);
        var dias = DiasOperados;
        if (UltimaLectura is { } anterior && Fecha(reloj, umbrales.Zona) > Fecha(anterior, umbrales.Zona))
        {
            dias++;
        }

        var monotonico = OperadoMonotonico + (transcurrido > TimeSpan.Zero ? transcurrido : TimeSpan.Zero);
        var siguiente = this with { DiasOperados = dias, UltimaLectura = reloj, OperadoMonotonico = monotonico };
        if (UltimaHoraConfiable is { } confiable && reloj > confiable.AddDays(siguiente.DiasEfectivos + umbrales.MargenDeSalto))
        {
            // El salto mismo no cuenta como día operado; los días que siga operando con el reloj dudoso sí.
            return (siguiente with { RelojDudoso = true, DiasOperados = RelojDudoso ? dias : DiasOperados }, LecturaDelReloj.Dudoso);
        }

        if (MayorHoraVista is { } mayor && reloj < mayor - umbrales.ToleranciaDeAtraso)
        {
            return (siguiente with { RelojDudoso = false }, LecturaDelReloj.Atrasado);
        }

        var nuevaMayor = MayorHoraVista is { } m && m > reloj ? m : reloj;
        return (siguiente with { MayorHoraVista = nuevaMayor, RelojDudoso = false }, LecturaDelReloj.Normal);
    }

    /// <summary>
    /// La fecha con la que se calcula el estado de los derechos: la mayor entre la de la mayor hora vista y la de la última hora confiable
    /// más los días operados. Atrasar el reloj no alarga nada y una hora dudosa no vence nada. Nula si nunca hubo hora.
    /// </summary>
    public DateOnly? FechaEfectiva(TimeZoneInfo zona)
    {
        ArgumentNullException.ThrowIfNull(zona);
        DateOnly? porVista = MayorHoraVista is { } mayor ? Fecha(mayor, zona) : null;
        DateOnly? porDias = UltimaHoraConfiable is { } confiable ? Fecha(confiable, zona).AddDays(DiasEfectivos) : null;
        return (porVista, porDias) switch
        {
            ({ } a, { } b) => a > b ? a : b,
            ({ } a, null) => a,
            (null, { } b) => b,
            _ => null,
        };
    }

    private static DateOnly Fecha(DateTimeOffset hora, TimeZoneInfo zona) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(hora, zona).DateTime);
}
