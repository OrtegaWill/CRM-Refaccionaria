using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Ventas (ven): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeVentas() : CuentasDelModulo(
    "ven",
    Rutas: 8,
    Permisos: 14,
    Migraciones: ["0001_documentos_lineas_y_reglas_de_descuento:825acc4a4907"]);
