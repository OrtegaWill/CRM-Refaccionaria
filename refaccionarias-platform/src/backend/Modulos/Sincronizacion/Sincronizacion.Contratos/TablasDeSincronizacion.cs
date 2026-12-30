using Plataforma.Compartido.Datos;

namespace Plataforma.Sincronizacion.Contratos;
/// <summary>
/// Tablas del módulo SYN y lo que la cuenta de operar puede hacer en cada una (IT-055, modelo-fisico.md §6). El instalador y el comando <c>migrar</c> conceden
/// estos privilegios tabla por tabla al terminar de migrar; una tabla que una migración crea y que no está aquí hace fallar la prueba de arquitectura.
/// Leer siempre está concedido; Insertar, Actualizar y Borrar solo donde el módulo los usa. <c>NoContrastable</c> marca las tablas que escribe el ORM o un SQL armado con el nombre de la tabla (no se pueden contrastar con el SQL del código).
/// Pendiente de decisión (modelo-fisico.md §6): la purga de eventos enviados (PurgaDeBandejaDeSalida) borra con la cuenta de la aplicación, y §6 pide no dar DELETE
/// en syn_bandeja_salida. Se declara lo que el código hace hoy; el envío al central (IT-411, DEC-243) actualiza solo estado y enviado_en (lo vigila
/// AC_IT055_1 en Arquitectura).
/// </summary>
public static class TablasDeSincronizacion
{
    public static DeclaracionDeTablas Declaracion { get; } = new("syn",
    [
        new("syn_alta_de_pc_clave", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar), // IT-693: idempotencia del alta de PC (central).
        new("syn_bandeja_contador", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_bandeja_entrada", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_bandeja_salida", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar | OperacionesDeTabla.Borrar),
        new("syn_cambio", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("syn_cambio_contador", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_codigo_activacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true),
        new("syn_codigo_enlace", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_desafio", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar | OperacionesDeTabla.Borrar, NoContrastable: true),
        new("syn_desafio_enlace", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_dispositivo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true),
        new("syn_emergencia", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_emergencia_local", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_emergencia_paso", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_enlace", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_conciliacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_estado_sucursal", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_intento_activacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar, NoContrastable: true),
        new("syn_intento_enlace", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar),
        new("syn_linea_base", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_linea_base_parte", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_orden", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_orden_recibida", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_pc_rechazo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_pc_rechazo_recibido", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("syn_revision", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_revision_clave", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar),
        new("syn_salto_folios", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar), // IT-1324: propuesta y firma del salto.
        new("syn_sucursal_enlace", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_tipo_dispositivo", OperacionesDeTabla.Leer, NoContrastable: true),
        new("syn_tipo_dispositivo_modulo", OperacionesDeTabla.Leer, NoContrastable: true),
        new("syn_token_enlace", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar),
        new("syn_version_contador", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_version_publicada", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("syn_version_publicada_parte", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("syn_version_recibida", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("syn_version_recibida_parte", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("syn_version_sucursal", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
    ]);
}
