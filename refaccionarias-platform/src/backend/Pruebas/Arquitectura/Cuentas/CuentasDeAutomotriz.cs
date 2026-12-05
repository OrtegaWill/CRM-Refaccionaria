using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Automotriz (aut): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeAutomotriz() : CuentasDelModulo(
    "aut",
    Rutas: 29,
    Permisos: 2,
    Migraciones: ["0001_catalogo_automotriz:adf4b6ed1286", "0002_carga_en_segundo_plano:5d61b8d9b508", "0003_cambios_pendientes_de_version:e4ad49da4d5a"]);
