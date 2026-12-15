using System.Globalization;
using Plataforma.Reportes.Contratos;

namespace Plataforma.Reportes.Dominio;

/// <summary>
/// Indicadores de taller V1 en la pantalla genérica (SPEC-REP-002 §5.3; módulo requerido: TAL; permiso <c>rep.taller.consultar</c>). La fórmula es la PROPUESTA en
/// <c>06-modules/taller/README.md</c> §8 y la valida el negocio (CP-REP-54).
/// </summary>
public static class ReportesDeTallerDefinidos
{
    private const string Modulo = "tal";
    private const string Grupo = "Taller";

    public static DefinicionDeReporte Reingresos { get; } = new(
        "taller-11", "Reingresos por garantía", Grupo, Modulo, TiempoDeReporte.Periodo, PermisosDeReportes.TallerConsultar, null,
        [new("desde", "Desde", "fecha", true), new("hasta", "Hasta", "fecha", true)], [], string.Empty,
        new Dictionary<string, IReadOnlyList<ColumnaDeReporte>>
        {
            [string.Empty] = [new("reingresos", "Reingresos por garantía", "entero"), new("entregadas", "Órdenes entregadas", "entero"), new("porcentaje", "Porcentaje", "porcentaje")],
        },
        "reingresos", null,
        [
            .. TotalDeReporte.Sumas("reingresos", "entregadas"),
            TotalDeReporte.Derivado("porcentaje", t => TotalDeReporte.Porcentaje(Numero(t, "reingresos"), Numero(t, "entregadas"))),
        ]);

    public static IReadOnlyList<DefinicionDeReporte> Todos { get; } = [Reingresos];

    private static decimal Numero(IReadOnlyDictionary<string, object?> totales, string clave) => Convert.ToDecimal(totales[clave], CultureInfo.InvariantCulture);
}
