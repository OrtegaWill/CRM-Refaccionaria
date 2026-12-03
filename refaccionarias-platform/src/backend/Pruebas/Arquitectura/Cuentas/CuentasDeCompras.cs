using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Compras (com): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeCompras() : CuentasDelModulo(
    "com",
    Rutas: 0,
    Permisos: 4,
    Migraciones: []);
