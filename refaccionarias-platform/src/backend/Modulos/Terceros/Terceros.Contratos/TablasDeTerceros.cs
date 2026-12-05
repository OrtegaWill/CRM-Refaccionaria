using Plataforma.Compartido.Datos;

namespace Plataforma.Terceros.Contratos;

/// <summary>
/// Tablas del módulo TER y lo que la cuenta de operar puede hacer en cada una (IT-055, modelo-fisico.md §6). El instalador y el comando <c>migrar</c> conceden
/// estos privilegios tabla por tabla al terminar de migrar; una tabla que una migración crea y que no está aquí hace fallar la prueba de arquitectura.
/// Leer siempre está concedido; Insertar, Actualizar y Borrar solo donde el módulo los usa. <c>NoContrastable</c> marca las tablas que escribe el ORM o un SQL armado con el nombre de la tabla (no se pueden contrastar con el SQL del código).
/// </summary>
public static class TablasDeTerceros
{
    public static DeclaracionDeTablas Declaracion { get; } = new("ter",
    [
        new("ter_clasificacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("ter_condicion_cliente", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("ter_condicion_proveedor", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("ter_contacto", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("ter_direccion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("ter_importacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("ter_tercero", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("ter_tercero_rol", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar),
        new("ter_tipo_unidad", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("ter_unidad", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("ter_unidad_propietario", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
    ]);
}
