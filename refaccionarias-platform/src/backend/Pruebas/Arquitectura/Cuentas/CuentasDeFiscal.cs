using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>
/// Cuentas de Fiscal (fis): lo que declara el módulo para las pruebas que cuentan (IT-064, SPEC-FIS-001 §6.1). Las 21 rutas de configuración, POST /comprobantes, POST /comprobantes/{id}/resolver, POST /cola/reanudar y las consultas GET /comprobantes, /{id}, /{id}/xml, /documentos/{documentoId} y /cola (IT-072), GET /comprobantes/{id}/pdf (IT-090) y GET /globales/propuesta, POST y GET /globales y GET /documentos-sin-comprobante (IT-092); la nota de crédito (IT-117) no agrega rutas; cancelar y sustituir agregan POST /comprobantes/{id}/cancelar y /sustituir (IT-119); descartar y verificar agregan POST /comprobantes/{id}/descartar y /verificar (IT-122); reintentar la nota de crédito agrega POST /comprobantes/{id}/reintentar (IT-161); la credencial del proveedor agrega PUT /emisor/proveedor y POST /emisor/proveedor/probar (IT-427); `fis/0009` guarda el emisor en el proveedor (IT-592); `fis/0010` deja opcional el certificado del comprobante cuando sella el proveedor (IT-594); la factura consolidada agrega POST /comprobantes/consolidado (IT-613) (emisor, sucursal, certificados, preparación, catálogos,
/// claves, unidades, impuestos, formas de pago y receptores); los siete permisos del módulo (IT-1358 agrega fis.global.elegir_forma_pago); la migración con su huella (`fis/0011` guarda la forma elegida de la global).
/// </summary>
public sealed record CuentasDeFiscal() : CuentasDelModulo(
    "fis",
    Rutas: 43,
    Permisos: 7,
    Migraciones: [
        "0001_configuracion_fiscal:dcf2f77cc02a",
        "0002_comprobantes_cola_bitacora:d5b65f41719e",
        "0003_factura_global:70957bd8d442",
        "0004_nota_de_credito:4c4467da809b",
        "0005_cancelacion_y_sustitucion:bf8f030ca90c",
        "0006_reintento_de_nota_de_credito:031636c5bbc5",
        "0007_solicitud_al_proveedor:9fe17eb5324c",
        "0008_tolerancia_de_centavos:6af430dfbabf",
        "0009_emisor_en_proveedor:1283a0f7e3d0",
        "0010_certificado_opcional_si_sella_el_proveedor:e4b643669a27",
        "0011_eleccion_de_forma_de_la_global:0ff8209678d2",
    ],

    // Revisar antes de facturar (IT-132) es de solo lectura y por contrato no pide idempotencia (SPEC-FIS-001 §6.1 punto 6).
    EscriturasSinIdempotencia: ["POST /api/v1/fis/comprobantes/revisar", "POST /api/v1/fis/emisor/proveedor/probar"]);
