using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>
/// Cuentas de Taller (tal): lo que declara el módulo para las pruebas que cuentan (IT-388, OC-06). 27 rutas: 18 de OC-07 (órdenes, recepción, listas, campos y borradores) y 9 de OC-08 (técnicos, bahías, asignaciones); 22 permisos de permisos.md §3.4;
/// las migraciones se declaran con su huella para que editarla una vez integrada haga fallar la prueba.
/// </summary>
public sealed record CuentasDeTaller() : CuentasDelModulo(
    "tal",
    Rutas: 27,
    Permisos: 22,
    Migraciones: ["0001_orden_recepcion_y_listas:99210bd5c6ff", "0002_tecnicos_bahias_y_asignaciones:75fcfde7c88c"]);
