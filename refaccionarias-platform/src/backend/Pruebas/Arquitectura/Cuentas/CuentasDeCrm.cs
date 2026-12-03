using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>
/// Cuentas de Seguimiento (crm): lo que declara el módulo para las pruebas que cuentan (IT-060, SPEC-CRM-001 §6.1). Parte 1: las rutas 1 a 11 (interacciones, tareas, responsables y pendientes);
/// la parte 2 suma seguimiento e indicadores. La migración se declara con su huella para que editarla una vez integrada haga fallar la prueba.
/// </summary>
public sealed record CuentasDeCrm() : CuentasDelModulo(
    "crm",
    Rutas: 11,
    Permisos: 2,
    Migraciones: [
        "0001_interacciones_y_tareas:c7222f800eb1",
    ]);
