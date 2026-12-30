using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Terceros (ter): lo que declara el módulo para las pruebas que cuentan (IT-037). La búsqueda de duplicados es una consulta por POST.</summary>
public sealed record CuentasDeTerceros() : CuentasDelModulo(
    "ter",
    Rutas: 38,
    Permisos: 9,
    Migraciones: [
        "0001_terceros_contactos_unidades:6b0fe4be3e52",
        "0002_importacion_de_terceros:be50fdf76887",
        "0003_telefono_normalizado:677a84687ece",
        "0004_exige_unidad:3bed96356c99",
        "0005_posible_duplicado_por_rfc:45d8ed2a2071",
    ],
    EscriturasSinIdempotencia:
    [
        "POST /api/v1/ter/terceros/buscar-duplicados",
    ]);
