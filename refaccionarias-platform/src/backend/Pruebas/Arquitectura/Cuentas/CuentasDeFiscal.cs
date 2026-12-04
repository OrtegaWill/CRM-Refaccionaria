using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>
/// Cuentas de Fiscal (fis): lo que declara el módulo para las pruebas que cuentan (IT-064, SPEC-FIS-001 §6.1). Las 21 rutas de configuración , POST /comprobantes y POST /comprobantes/{id}/resolver (IT-072) (emisor, sucursal, certificados, preparación, catálogos,
/// claves, unidades, impuestos, formas de pago y receptores); los seis permisos del módulo; la migración con su huella.
/// </summary>
public sealed record CuentasDeFiscal() : CuentasDelModulo(
    "fis",
    Rutas: 23,
    Permisos: 6,
    Migraciones: [
        "0001_configuracion_fiscal:dcf2f77cc02a",
        "0002_comprobantes_cola_bitacora:e8589f064ddf",
    ]);
