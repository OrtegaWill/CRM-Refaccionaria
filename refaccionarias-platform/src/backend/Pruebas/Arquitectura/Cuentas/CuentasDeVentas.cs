using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Ventas (ven): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeVentas() : CuentasDelModulo(
    "ven",
    Rutas: 26,
    Permisos: 15,
    Migraciones: ["0001_documentos_lineas_y_reglas_de_descuento:825acc4a4907", "0002_cotizaciones:1cecc8f68212", "0003_cancelaciones_y_devoluciones:b6e3085cb5de", "0004_aplicacion_de_saldo_favor:fe16735b4485", "0005_indice_de_ultima_descripcion_para_reportes:fecbae38429b", "0006_parametros_de_referencia:7cd04cb3a4dc", "0007_indice_de_cierre_de_cotizaciones:8caa72776a5e", "0008_devolucion_de_importe_cero:07804c9bc0c8", "0009_anticipos:8093d9cf29af", "0010_documento_vigente_por_origen:ea8f68e8274a", "0011_indice_de_documentos_por_fecha_local:fbfa8ed9ff21", "0012_indice_del_historial_del_cliente:b60340e80f2d", "0013_contexto_de_busqueda_en_cotizaciones:c5ceb806dc05", "0014_observaciones_de_cancelacion_y_devolucion:92284eb36d67", "0015_unidad_en_documento:fa44df93dba8", "0016_origen_del_precio:eceb22b0fae2", "0017_unidad_en_cotizacion:7fbf0aa08782", "0018_llaves_foraneas:8b9fe041a293"],

    // Calcular y convertir son de solo lectura: no escriben nada y por contrato no piden idempotencia (SPEC-VEN-001 §6.1; SPEC-VEN-002 §5.1, convertir es una preparación sin efecto).
    EscriturasSinIdempotencia: ["POST /api/v1/ven/precios/calcular", "POST /api/v1/ven/cotizaciones/{id:guid}/convertir", "POST /api/v1/ven/devoluciones/calcular"]);
