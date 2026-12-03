using System.Globalization;
using System.Text.Json;
using System.Xml;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>Encabezado de un archivo exportado (SPEC-REP-001 §6.1 punto 4): empresa, sucursal, título, periodo, filtros en palabras, quién lo generó y cuándo.</summary>
public sealed record EncabezadoDeArchivo(string Empresa, string Sucursal, string Titulo, string Periodo, IReadOnlyList<(string Nombre, string Valor)> Filtros, string GeneradoPor, DateTimeOffset GeneradoEn, string Zona);

/// <summary>Un total listo para el archivo: su título, su tipo y su valor (los de costo ya no están si no hay permiso).</summary>
public sealed record TotalParaArchivo(string Clave, string Titulo, string Tipo, object? Valor);

/// <summary>Escribe un archivo por partes: el encabezado y las columnas, las filas conforme llegan y, al final, los totales y los avisos.</summary>
public interface IEscritorDeArchivo : IAsyncDisposable
{
    string TipoDeContenido { get; }

    string Extension { get; }

    void Iniciar(EncabezadoDeArchivo encabezado, IReadOnlyList<ColumnaDeReporte> columnas);

    void Filas(IReadOnlyList<IReadOnlyDictionary<string, object?>> filas);

    void Terminar(IReadOnlyList<TotalParaArchivo> totales, IReadOnlyList<AvisoDeReporte> avisos);
}

/// <summary>Cómo se ve un valor de una columna, igual en los dos formatos.</summary>
internal static class ValoresDeArchivo
{
    /// <summary>Quita los caracteres que XML no admite (el contenido no se altera de otro modo).</summary>
    public static string Limpiar(string? texto) => texto is null ? string.Empty : new string([.. texto.Where(c => XmlConvert.IsXmlChar(c) || char.IsSurrogate(c))]);

    public static bool EsNumerico(string tipo) => tipo is "importe" or "costo" or "cantidad" or "porcentaje" or "entero";

    public static decimal? Numero(object? v) =>
        v switch
        {
            null => null,
            decimal d => d,
            long l => l,
            int i => i,
            double f => (decimal)f,
            JsonElement { ValueKind: JsonValueKind.Number } e => e.GetDecimal(),
            string s when decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
            _ => null,
        };

    /// <summary>La fecha como día de calendario (sin hora), o la fecha y hora en la zona de la sucursal.</summary>
    public static DateTime? Fecha(object? v, string zona, bool conHora)
    {
        DateTime? local = v switch
        {
            null => null,
            DateOnly d => d.ToDateTime(TimeOnly.MinValue),
            DateTimeOffset o => TimeZoneInfo.ConvertTime(o, ZonaDe(zona)).DateTime,
            DateTime t => t,
            string s when DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var o2) && s.Length > 10 => TimeZoneInfo.ConvertTime(o2, ZonaDe(zona)).DateTime,
            string s when DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d2) => d2.ToDateTime(TimeOnly.MinValue),
            _ => null,
        };
        return local is { } l ? (conHora ? l : l.Date) : null;
    }

    private static TimeZoneInfo ZonaDe(string zona)
    {
        try
        {
            return TimeZoneConverter.TZConvert.GetTimeZoneInfo(zona);
        }
#pragma warning disable CA1031 // Una zona desconocida no impide exportar: se usa la universal.
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
#pragma warning restore CA1031
        {
            return TimeZoneInfo.Utc;
        }
    }

    /// <summary>El texto de un valor: una persona (<c>{ id, nombre }</c>) es su nombre; un lógico, «Sí» o «No».</summary>
    public static string Texto(object? v, string tipo, string zona)
    {
        switch (v)
        {
            case null:
                return string.Empty;
            case bool b:
                return b ? "Sí" : "No";
            case string s:
                return s;
            case Guid g:
                return g.ToString();
        }

        if (tipo == "persona")
        {
            var json = JsonSerializer.SerializeToElement(v);
            if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty("nombre", out var n))
            {
                return n.GetString() ?? string.Empty;
            }
        }

        return v switch
        {
            DateOnly or DateTimeOffset or DateTime => Fecha(v, zona, tipo == "fechaHora")?.ToString(tipo == "fechaHora" ? "yyyy-MM-dd HH:mm:ss" : "yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty,
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => v.ToString() ?? string.Empty,
        };
    }
}
