using Plataforma.Compartido;

namespace Plataforma.Core.Dominio;

/// <summary>El día de un instante en la zona horaria de la empresa: lo usa el límite diario de bloqueos (DEC-085).</summary>
public static class ZonaDelNegocio
{
    /// <summary>La fecha local de <paramref name="instante"/> en la zona IANA indicada. Una zona desconocida se trata como UTC.</summary>
    public static DateOnly DiaLocal(DateTimeOffset instante, string? zonaHoraria)
    {
        var zona = (string.IsNullOrWhiteSpace(zonaHoraria) ? null : ZonasHorarias.Buscar(zonaHoraria)) ?? TimeZoneInfo.Utc;
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instante, zona).DateTime);
    }
}
