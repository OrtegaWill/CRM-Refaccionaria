namespace Plataforma.Taller.Dominio;

/// <summary>
/// Pieza que vuelve después del cierre (SPEC-TAL-004 §6.1 punto 9; IT-554, OC-19b). Es la devolución de SPEC-TAL-003 (misma tabla, misma compensación) con <c>reponer: false</c> y otro tope.
/// Reglas puras.
/// </summary>
public static class Reingresos
{
    public const string AccionDeRenglon = "pieza_reingresada";

    /// <summary>Se reingresa con la orden en <c>lista_entrega</c>, <c>entregada</c> o <c>cancelada</c> (una pieza que se dio por perdida y apareció).</summary>
    public static bool AdmiteReingresar(string estado) =>
        estado is EstadosDeOrden.ListaEntrega or EstadosDeOrden.Entregada or EstadosDeOrden.Cancelada;

    /// <summary>
    /// El tope: <c>consumida − cobrada + devuelta</c>, donde <paramref name="devuelta"/> es lo que VEN ya devolvió de esa línea (cero si no hubo documento). Lo ya reingresado no se resta aparte:
    /// cada reingreso baja la consumida. Nunca negativo.
    /// </summary>
    public static decimal Tope(decimal consumida, decimal cobrada, decimal devuelta) => Math.Max(0m, consumida - cobrada + devuelta);
}

/// <summary>Si una garantía sigue activa y, si no, por qué.</summary>
public sealed record EstadoDeGarantia(bool Activa, string? MotivoInactiva);

/// <summary>Vigencia de una garantía al consultarla (SPEC-TAL-004 §6.1 punto 10; AC-TAL-20; IT-554). No hay tarea que la venza: se calcula con la fecha local y la última lectura.</summary>
public static class Garantias
{
    public const string VencidaPorFecha = "fecha";
    public const string VencidaPorUso = "uso";

    /// <summary>
    /// Activa si la fecha local no pasa de <paramref name="hastaFecha"/> (el día final cuenta) y la última lectura no pasa de <paramref name="hastaUso"/> (la lectura igual al límite sigue
    /// cubierta, duda R3). Con los dos límites vence el que llegue primero; si vencieron los dos, el motivo es la fecha. Sin lectura en la unidad, el uso no la vence.
    /// </summary>
    public static EstadoDeGarantia Estado(DateOnly hoyLocal, DateOnly? hastaFecha, decimal? ultimaLectura, decimal? hastaUso)
    {
        if (hastaFecha is { } f && hoyLocal > f)
        {
            return new EstadoDeGarantia(false, VencidaPorFecha);
        }

        if (hastaUso is { } u && ultimaLectura is { } l && l > u)
        {
            return new EstadoDeGarantia(false, VencidaPorUso);
        }

        return new EstadoDeGarantia(true, null);
    }
}
