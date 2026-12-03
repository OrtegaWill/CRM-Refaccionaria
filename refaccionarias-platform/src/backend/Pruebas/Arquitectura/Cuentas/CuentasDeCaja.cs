using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Caja (pos): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeCaja() : CuentasDelModulo(
    "pos",
    Rutas: 0,
    Permisos: 6,
    Migraciones: []);
