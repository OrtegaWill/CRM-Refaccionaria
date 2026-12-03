using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Core (core): lo que declara el módulo para las pruebas que cuentan (IT-037). Rutas administrativas y de sesión de CORE: ninguna crea un documento de negocio, así que no llevan Idempotency-Key.</summary>
public sealed record CuentasDeCore() : CuentasDelModulo(
    "core",
    Rutas: 57,
    Permisos: 8,
    Migraciones: [
        "0001_organizacion_empresa_sucursal:7ce55aba0128",
        "0002_usuario_sesion_rol_asignacion:f72923240d2b",
        "0003_permisos_y_roles_semilla:72046d293ed2",
        "0004_politica_de_acceso:9cd9b7219349",
        "0005_autorizaciones_bitacora_configuracion:fac2bb90fcd8",
        "0006_modulo_ter_requiere_cat:b4a4808ee8d7",
        "0007_autorizacion_pendiente_unica:e4e3b02b65f4",
        "0008_autorizacion_descripcion_y_detalles:f9d1ae73e085",
        "0009_serie_folios_emitidos:b01293737c63",
        "0010_forma_pago_tipo_y_referencia:182a2f6f1b7f",
        "0011_autorizacion_reservada:441be0ea7892",
        "0012_roles_semilla_de_origen:fb6085f9571f",
        "0013_indice_de_excepciones_para_reportes:506ba99f03a3",
    ],
    EscriturasSinIdempotencia:
    [
        "POST /api/v1/core/sesiones",
        "POST /api/v1/core/sesiones/renovar",
        "DELETE /api/v1/core/sesiones",
        "POST /api/v1/core/sesiones/verificar",
        "POST /api/v1/core/sesiones/contrasena",
        "POST /api/v1/core/empresas",
        "PUT /api/v1/core/empresas/{id:guid}",
        "POST /api/v1/core/sucursales",
        "PUT /api/v1/core/sucursales/{id:guid}",
        "POST /api/v1/core/sucursales/{id:guid}/suspender",
        "POST /api/v1/core/sucursales/{id:guid}/reactivar",
        "POST /api/v1/core/sucursales/{id:guid}/baja",
        "POST /api/v1/core/usuarios",
        "PUT /api/v1/core/usuarios/{id:guid}",
        "POST /api/v1/core/usuarios/{id:guid}/bloquear",
        "POST /api/v1/core/usuarios/{id:guid}/desbloquear",
        "POST /api/v1/core/usuarios/{id:guid}/desactivar",
        "POST /api/v1/core/usuarios/{id:guid}/restablecer-contrasena",
        "POST /api/v1/core/usuarios/{id:guid}/reactivar",
        "POST /api/v1/core/usuarios/{id:guid}/asignaciones",
        "DELETE /api/v1/core/usuarios/{id:guid}/asignaciones/{asignacionId:guid}",
        "POST /api/v1/core/roles",
        "PUT /api/v1/core/roles/{id:guid}",
        "POST /api/v1/core/roles/{id:guid}/copiar",
        "POST /api/v1/core/autorizaciones/{id:guid}/aprobar",
        "POST /api/v1/core/autorizaciones/{id:guid}/rechazar",
        "POST /api/v1/core/archivos",
    ]);
