using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>
/// Cuentas de Taller (tal): lo que declara el módulo para las pruebas que cuentan (IT-388, OC-06). 18 rutas de OC-07 (órdenes, recepción, listas, campos y borradores; las de OC-08 se suman después); 22 permisos de permisos.md §3.4;
/// la migración se declara con su huella para que editarla una vez integrada haga fallar la prueba.
/// </summary>
public sealed record CuentasDeTaller() : CuentasDelModulo(
    "tal",
    Rutas: 18,
    Permisos: 22,
    Migraciones: ["0001_orden_recepcion_y_listas:99210bd5c6ff"]);
