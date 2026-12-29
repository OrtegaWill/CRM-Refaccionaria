using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Finanzas (fin): lo que declara el módulo para las pruebas que cuentan (IT-037, IT-043).</summary>
public sealed record CuentasDeFinanzas() : CuentasDelModulo(
    "fin",
    Rutas: 26,
    Permisos: 10,
    Migraciones: [
        "0001_credito_documentos_abonos_saldos_favor:8dabaca04709",
        "0002_candado_de_cliente:69f268c01a64",
        "0003_saldos_iniciales:550650108894",
        "0004_operacion_de_reversa_de_la_carga:1243a80f5403",
        "0005_operaciones_de_reversa_de_saldos_iniciales:0abc75e8dc79",
        "0006_devoluciones_de_abonos:5457a76f99cc",
        "0007_indices_de_cartera_y_abonos:23ee84d624fe",
        "0008_por_pagar_candado_saldo_favor_proveedor:607e5cbc9f45",
        "0009_pagos_a_proveedores:e8d6bb97deeb",
        "0010_saldo_favor_proveedor_reversa_de_aplicacion:13fa3b44f5c8",
        "0011_descuento_por_liquidacion:2c0e1a0a1473",
    ]);
