using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Inventarios (inv): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeInventarios() : CuentasDelModulo(
    "inv",
    Rutas: 42,
    Permisos: 10,
    Migraciones: [
        "0001_almacenes_movimientos_saldos_reservas:762b0c265e03",
        "0002_conteos_ajustes_traspasos:753ff5bbda3e",
    ]);
