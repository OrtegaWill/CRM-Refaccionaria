using Plataforma.Compartido;

namespace Plataforma.Core.Dominio;

/// <summary>Límites de un día local en instantes UTC. Un día de cambio de horario dura 23 o 25 horas y no se pierde ni repite nada.</summary>
public static class CalendarioDeReportes
{
    /// <summary>El instante en que empieza el día local <paramref name="fecha"/> en la zona; si la medianoche no existe (salto de hora), la primera hora válida.</summary>
    public static DateTimeOffset InicioDelDia(DateOnly fecha, string? zonaHoraria)
    {
        var zona = (string.IsNullOrWhiteSpace(zonaHoraria) ? null : ZonasHorarias.Buscar(zonaHoraria)) ?? TimeZoneInfo.Utc;
        var local = DateTime.SpecifyKind(fecha.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        while (zona.IsInvalidTime(local))
        {
            local = local.AddMinutes(30);
        }

        var offset = zona.IsAmbiguousTime(local) ? zona.GetAmbiguousTimeOffsets(local).Max() : zona.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    public static IReadOnlyList<(DateOnly Fecha, DateTimeOffset Inicio, DateTimeOffset Fin)> Dias(DateOnly desde, DateOnly hasta, string? zonaHoraria)
    {
        var dias = new List<(DateOnly, DateTimeOffset, DateTimeOffset)>();
        var inicio = InicioDelDia(desde, zonaHoraria);
        for (var f = desde; f <= hasta; f = f.AddDays(1))
        {
            var fin = InicioDelDia(f.AddDays(1), zonaHoraria);
            dias.Add((f, inicio, fin));
            inicio = fin;
        }

        return dias;
    }
}
