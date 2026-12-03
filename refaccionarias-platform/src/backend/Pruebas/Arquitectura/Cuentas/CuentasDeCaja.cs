using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Caja (pos): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeCaja() : CuentasDelModulo(
    "pos",
    Rutas: 22,
    Permisos: 6,
    Migraciones: [
        "0001_cajas_turnos_movimientos_cortes_pagos:152250f4df5c",
        "0002_corte_motivo:fd4cccfda4dc",
        "0003_abono_cobrado:d356e59d643c",
    ]);
