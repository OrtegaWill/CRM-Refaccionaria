using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>
/// Cuentas de Seguimiento (crm): lo que declara el módulo para las pruebas que cuentan (IT-060, SPEC-CRM-001 §6.1). Las rutas 1 a 13 (interacciones, tareas, responsables, pendientes, seguimiento e indicadores), 14 a 23 (etapas y oportunidades, IT-417) y 24 a 28 (prospectos, IT-425) y 29 (embudo, IT-435);
/// la migración se declara con su huella para que editarla una vez integrada haga fallar la prueba.
/// </summary>
public sealed record CuentasDeCrm() : CuentasDelModulo(
    "crm",
    Rutas: 29,
    Permisos: 4,
    Migraciones: [
        "0001_interacciones_y_tareas:c7222f800eb1",
        "0002_indices_del_historial_por_sucursal:efed27c40018",
        "0003_etapas_y_oportunidades:83ccfc996f05",
        "0004_prospecto_dato:1dea14ed4ffe",
    ]);
