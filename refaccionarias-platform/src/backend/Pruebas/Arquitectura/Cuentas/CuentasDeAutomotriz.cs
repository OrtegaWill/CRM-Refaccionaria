using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Automotriz (aut): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeAutomotriz() : CuentasDelModulo(
    "aut",
    Rutas: 0,
    Permisos: 2,
    Migraciones: []);
