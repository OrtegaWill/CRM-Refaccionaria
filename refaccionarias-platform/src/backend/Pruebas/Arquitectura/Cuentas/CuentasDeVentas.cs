using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Ventas (ven): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeVentas() : CuentasDelModulo(
    "ven",
    Rutas: 8,
    Permisos: 15,
    Migraciones: ["0001_documentos_lineas_y_reglas_de_descuento:825acc4a4907"],

    // Calcular es de solo lectura: no escribe nada y por contrato no pide idempotencia (SPEC-VEN-001 §6.1).
    EscriturasSinIdempotencia: ["POST /api/v1/ven/precios/calcular"]);
