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

    public static DefinicionDeReporte IngresosManoDeObra { get; } = Ingresos("taller-7", "Ingresos por mano de obra");

    public static DefinicionDeReporte IngresosRefacciones { get; } = Ingresos("taller-8", "Ingresos por refacciones");

    public static IReadOnlyList<DefinicionDeReporte> Todos { get; } = [IngresosManoDeObra, IngresosRefacciones, Reingresos];

    /// <summary>Indicadores 7 y 8 (IT-803): venta neta sin impuestos y documentos. Sin <c>tal.importe.consultar</c> el ejecutor omite <c>importe</c>.</summary>
    private static DefinicionDeReporte Ingresos(string clave, string titulo) => new(
        clave, titulo, Grupo, Modulo, TiempoDeReporte.Periodo, PermisosDeReportes.TallerConsultar, null,
        [new("desde", "Desde", "fecha", true), new("hasta", "Hasta", "fecha", true)], [], string.Empty,
        new Dictionary<string, IReadOnlyList<ColumnaDeReporte>>
        {
            [string.Empty] = [new("importe", "Importe", "moneda"), new("documentos", "Documentos", "entero")],
        },
        "importe", null,
        [.. TotalDeReporte.Sumas("importe", "documentos")]);

    private static decimal Numero(IReadOnlyDictionary<string, object?> totales, string clave) => Convert.ToDecimal(totales[clave], CultureInfo.InvariantCulture);
}
