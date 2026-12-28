using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Sincronizacion (syn): lo que declara el módulo para las pruebas que cuentan (IT-037). Rutas de dispositivos y activación de SYN: ninguna crea un documento de negocio. Las del enlace (IT-406), también las de versiones (IT-503), solo las mapea el central y no cuentan aquí.</summary>
public sealed record CuentasDeSincronizacion() : CuentasDelModulo(
    "syn",
    Rutas: 19,
    Permisos: 8,
    Migraciones: [
        "0001_dispositivos_activacion_y_desafios:d0b1a5ce9e60",
        "0002_bandeja_de_salida:0798ee4651a5",
        "0003_nombre_de_pc_unico_entre_no_revocadas:567782b74060",
        "0004_operacion_de_cada_evento:d1b0abc7602f",
        "0005_modulos_aut_y_fin_por_tipo_de_pc:4ed5c5e64fc8",
        "0006_modulo_rep_por_tipo_de_pc:f39b4c3249d6",
        "0007_modulo_crm_por_tipo_de_pc:9e200b0aeb60",
        "0008_modulo_fis_por_tipo_de_pc:05b3e3141a48",
        "0009_limites_por_origen_y_por_codigo:613a4dbd66f0",
        "0010_modulos_de_taller_por_tipo_de_pc:d2eb4e472e1e",
        "0011_enlace_con_el_central:77d9dfc27022",
        "0012_recepcion_y_latido:8955e615154e",
        "0013_aplicacion_y_cola_de_revision:069f80ba4556",
        "0014_linea_base_y_conciliacion:84d3b6cf52ce",
        "0015_versiones_completas:b7113e3b6569",
        "0016_modulo_rep_en_pc_de_taller:d6de88382e3e",
        "0017_cambios_y_ordenes:cd992ba08640",
        "0018_emergencia:b97a4aaddf60",
        "0019_secuencia_por_epoca:5c5ad0b61250",
        "0020_reenvio_de_pcs:57f9dd994d62",
        "0021_entrega_de_orden:4e6df6323dbd",
        "0022_conciliacion_de_emergencia:d87f1699700b",
        "0023_huella_del_borrador:79cfb40a0c85",
        "0024_version_en_espera:aee9db772ba2",
        "0025_orden_emitida_en:b751406966b9",
        "0026_alta_de_pc_clave:26fb99a36578",
        "0027_rechazos_de_pc:c47091e5a57f",
        "0028_huella_del_equipo:a24d22b9a972",
        "0029_tipos_movil_y_tableta:458658462067",
    ],
    EscriturasSinIdempotencia:
    [
        "POST /api/v1/syn/dispositivos",
        "PATCH /api/v1/syn/dispositivos/{id:guid}",
        "POST /api/v1/syn/dispositivos/{id:guid}/codigo",
        "DELETE /api/v1/syn/dispositivos/{id:guid}/codigo",
        "POST /api/v1/syn/dispositivos/{id:guid}/suspender",
        "POST /api/v1/syn/dispositivos/{id:guid}/reactivar",
        "POST /api/v1/syn/dispositivos/{id:guid}/revocar",
        "POST /api/v1/syn/activacion",
        "POST /api/v1/syn/activacion/equipo",
        "POST /api/v1/syn/activacion/movil",
        "POST /api/v1/syn/desafios",
    ]);
