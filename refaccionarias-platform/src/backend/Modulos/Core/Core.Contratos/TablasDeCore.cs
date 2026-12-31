using Plataforma.Compartido.Datos;

namespace Plataforma.Core.Contratos;
/// <summary>
/// Tablas del módulo CORE y lo que la cuenta de operar puede hacer en cada una (IT-055, modelo-fisico.md §6). El instalador y el comando <c>migrar</c> conceden
/// estos privilegios tabla por tabla al terminar de migrar; una tabla que una migración crea y que no está aquí hace fallar la prueba de arquitectura.
/// Leer siempre está concedido; Insertar, Actualizar y Borrar solo donde el módulo los usa. <c>NoContrastable</c> marca las tablas que escribe el ORM o un SQL armado con el nombre de la tabla (no se pueden contrastar con el SQL del código).
/// core_bitacora, core_intento_de_acceso (portal, IT-586) y core_acceso_de_sucursal (central, IT-690) son de solo inserción (modelo-fisico.md §6, BR-CORE-003): sin Actualizar ni Borrar.
/// </summary>
public static class TablasDeCore
{
    public static DeclaracionDeTablas Declaracion { get; } = new("core",
    [
        new("core_archivo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("core_archivo_vinculo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("core_asignacion_rol", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar | OperacionesDeTabla.Borrar, NoContrastable: true),
        new("core_autorizacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("core_aviso", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar),
        new("core_aviso_lectura", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar),
        new("core_bitacora", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("core_division_territorial", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true),
        new("core_empresa", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true),
        new("core_forma_pago", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true),
        new("core_idempotencia", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar | OperacionesDeTabla.Borrar),
        new("core_licencia", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("core_licencia_tiempo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("core_instalacion_marca", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("core_modulo", OperacionesDeTabla.Leer),
        new("core_modulo_habilitado", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("core_moneda", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true),
        new("core_motivo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true),
        new("core_organizacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true),
        new("core_parametro_definicion", OperacionesDeTabla.Leer),
        new("core_parametro_valor", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar | OperacionesDeTabla.Borrar),
        new("core_permiso", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true),
        new("core_rol", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true),
        new("core_rol_permiso", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar | OperacionesDeTabla.Borrar, NoContrastable: true),
        new("core_serie_folio", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("core_sesion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true),
        new("core_sucursal", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true),
        new("core_tarea_ejecucion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("core_usuario", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar, NoContrastable: true),
        new("core_acceso_portal", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("core_codigo_recuperacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar | OperacionesDeTabla.Borrar),
        new("core_intento_de_acceso", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("core_invitacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("core_segundo_factor", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("core_sesion_portal", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("core_credencial_central", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("core_sesion_emergencia", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("core_acceso_de_sucursal", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("core_adopcion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
    ]);
}
