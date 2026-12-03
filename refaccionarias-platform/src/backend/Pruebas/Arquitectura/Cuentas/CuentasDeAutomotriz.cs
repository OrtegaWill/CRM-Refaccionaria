using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Automotriz (aut): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeAutomotriz() : CuentasDelModulo(
    "aut",
    Rutas: 21,
    Permisos: 2,
    Migraciones: ["0001_catalogo_automotriz:798a94a30faa"]);
