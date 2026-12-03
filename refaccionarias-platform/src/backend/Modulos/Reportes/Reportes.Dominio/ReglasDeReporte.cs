using Plataforma.Compartido;

namespace Plataforma.Reportes.Dominio;

/// <summary>Reglas comunes de los reportes (SPEC-REP-001 §6.1 punto 1), sin acceso a datos.</summary>
public static class ReglasDeReporte
{
    public const int TamanoPorOmision = 50;
    public const int TamanoMaximo = 200;

    /// <summary>Valida las fechas del periodo: obligatorias, <c>desde</c> no posterior a <c>hasta</c> y no más de <paramref name="maximoDias"/> días (inclusivos).</summary>
    public static Resultado<(DateOnly Desde, DateOnly Hasta)> ValidarPeriodo(DateOnly? desde, DateOnly? hasta, int maximoDias, int maximoExportacionDias)
    {
        if (desde is null)
        {
            return Resultado.Fallo<(DateOnly, DateOnly)>(ErroresReportes.PeriodoRequerido("desde"));
        }

        if (hasta is null)
        {
            return Resultado.Fallo<(DateOnly, DateOnly)>(ErroresReportes.PeriodoRequerido("hasta"));
        }

        if (hasta < desde)
        {
            return Resultado.Fallo<(DateOnly, DateOnly)>(ErroresReportes.PeriodoInvertido());
        }

        var dias = hasta.Value.DayNumber - desde.Value.DayNumber + 1;
        return dias > maximoDias
            ? Resultado.Fallo<(DateOnly, DateOnly)>(ErroresReportes.PeriodoExcedeMaximo(maximoDias, dias <= maximoExportacionDias))
            : Resultado.Correcto((desde.Value, hasta.Value));
    }

    /// <summary>La clave de orden pedida (<c>-clave</c> para descendente) debe ser una columna permitida del reporte; sin ella, la de omisión.</summary>
    public static Resultado<(string Clave, bool Descendente)> ValidarOrden(string? orden, string porOmision, IEnumerable<string> clavesPermitidas)
    {
        var texto = string.IsNullOrWhiteSpace(orden) ? porOmision : orden.Trim();
        var descendente = texto.StartsWith('-');
        var clave = descendente ? texto[1..] : texto;
        return clavesPermitidas.Contains(clave, StringComparer.Ordinal)
            ? Resultado.Correcto((clave, descendente))
            : Resultado.Fallo<(string, bool)>(ErroresReportes.DatosInvalidos("orden", "La columna no existe en este reporte."));
    }

    /// <summary>Importes de línea (hasta seis decimales) a centavos, mitad hacia arriba (DEC-142).</summary>
    public static decimal ACentavos(decimal importe) => Math.Round(importe, 2, MidpointRounding.AwayFromZero);

    /// <summary>Porcentaje a dos decimales con importes sin redondear; nulo si el divisor no es mayor que cero.</summary>
    public static decimal? Porcentaje(decimal parte, decimal divisor) => divisor > 0 ? Math.Round(100m * parte / divisor, 2, MidpointRounding.AwayFromZero) : null;
}
