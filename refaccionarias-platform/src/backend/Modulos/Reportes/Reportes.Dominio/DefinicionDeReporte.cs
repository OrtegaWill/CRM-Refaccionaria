namespace Plataforma.Reportes.Dominio;

/// <summary>Una columna de la respuesta. <c>Tipo</c>: texto, codigo, fecha, fechaHora, importe, costo, cantidad, porcentaje, entero, logico o persona (SPEC-REP-001 §6.1 punto 1).</summary>
public sealed record ColumnaDeReporte(string Clave, string Titulo, string Tipo, bool EsCosto = false);

/// <summary>Un filtro que el reporte admite (lo que <c>GET /rep</c> anuncia a la pantalla común).</summary>
public sealed record FiltroDeReporte(string Clave, string Titulo, string Tipo, bool Obligatorio = false, IReadOnlyList<string>? Opciones = null);

public enum TiempoDeReporte
{
    /// <summary>Lleva <c>desde</c> y <c>hasta</c>.</summary>
    Periodo,

    /// <summary>Muestra la situación al generarse.</summary>
    Momento,
}

/// <summary>
/// Definición declarativa de un reporte (SPEC-REP-001 §12): clave, módulo requerido, permisos (general y de alcance propio), filtros, agrupaciones y columnas por agrupación.
/// Sin lógica: los datos los pide el ejecutor al módulo dueño.
/// </summary>
public sealed record DefinicionDeReporte(
    string Clave,
    string Titulo,
    string Grupo,
    string Modulo,
    TiempoDeReporte Tiempo,
    string PermisoGeneral,
    string? PermisoPropio,
    IReadOnlyList<FiltroDeReporte> Filtros,
    IReadOnlyList<string> Agrupaciones,
    string AgrupacionPorOmision,
    IReadOnlyDictionary<string, IReadOnlyList<ColumnaDeReporte>> ColumnasPorAgrupacion,
    string OrdenPorOmision,
    IReadOnlyDictionary<string, string>? OrdenPorAgrupacion = null,
    IReadOnlyList<TotalDeReporte>? Totales = null)
{
    public static bool AdmiteEmpresa => true;

    /// <summary>Los totales que declara el reporte y cómo se juntan entre sucursales.</summary>
    public IReadOnlyList<TotalDeReporte> TotalesDeclarados => Totales ?? [];

    /// <summary>Las columnas de la agrupación (o las únicas del reporte, con clave vacía).</summary>
    public IReadOnlyList<ColumnaDeReporte> ColumnasDe(string? agrupar) =>
        ColumnasPorAgrupacion.TryGetValue(agrupar ?? string.Empty, out var columnas) ? columnas : [];

    public string OrdenDe(string? agrupar) => OrdenPorAgrupacion is not null && agrupar is not null && OrdenPorAgrupacion.TryGetValue(agrupar, out var orden) ? orden : OrdenPorOmision;
}
