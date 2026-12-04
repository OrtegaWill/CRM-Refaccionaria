using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Caja (pos): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeCaja() : CuentasDelModulo(
    "pos",
    Rutas: 24,
    Permisos: 6,
    Migraciones: [
        "0001_cajas_turnos_movimientos_cortes_pagos:152250f4df5c",
        "0002_corte_motivo:fd4cccfda4dc",
        "0003_abono_cobrado:65ec31e10cf7",
        "0004_corte_intento_huella:3d8f2d6fde78",
        "0005_indice_de_cobros_para_reportes:17a2d23dd8d3",
        "0006_anticipo_cobrado:4817bf767ec5",
    ]);
