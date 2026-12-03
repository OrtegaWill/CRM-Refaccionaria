using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Finanzas (fin): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeFinanzas() : CuentasDelModulo(
    "fin",
    Rutas: 0,
    Permisos: 4,
    Migraciones: []);
