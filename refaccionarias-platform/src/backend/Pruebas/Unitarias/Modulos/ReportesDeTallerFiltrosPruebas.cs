using Plataforma.Reportes.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Modulos;

public sealed class ReportesDeTallerFiltrosPruebas
{
    // Regresión: la pantalla genérica toma el periodo de los filtros «desde» y «hasta»; sin ellos consultaba sin fechas y el servidor respondía 422 (rep.periodo.requerido). SPEC-REP-002 §5.3.
    [Fact]
    public void Todo_reporte_de_taller_por_periodo_declara_desde_y_hasta()
    {
        foreach (var d in ReportesDeTallerDefinidos.Todos.Where(d => d.Tiempo == TiempoDeReporte.Periodo))
        {
            Assert.Contains(d.Filtros, f => f.Clave == "desde" && f.Obligatorio);
            Assert.Contains(d.Filtros, f => f.Clave == "hasta" && f.Obligatorio);
        }
    }
}
