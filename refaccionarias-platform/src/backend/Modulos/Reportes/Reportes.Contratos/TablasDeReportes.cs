using Plataforma.Compartido.Datos;

namespace Plataforma.Reportes.Contratos;

/// <summary>
/// Tablas del módulo REP y lo que la cuenta de operar puede hacer en cada una (IT-055, modelo-fisico.md §6). REP no tiene tablas propias en E1: sus migraciones solo
/// siembran parámetros en las tablas de CORE y sus reportes leen lo ajeno por los contratos de cada módulo. La declaración existe, vacía, para que el módulo conste y
/// para que una tabla nueva de REP haga fallar la prueba de arquitectura hasta que se declare.
/// </summary>
public static class TablasDeReportes
{
    public static DeclaracionDeTablas Declaracion { get; } = new("rep", []);
}
