using Plataforma.Compartido.Datos;

namespace Plataforma.Compras.Contratos;

/// <summary>
/// Tablas del módulo COM y lo que la cuenta de operar puede hacer en cada una (IT-055, modelo-fisico.md §6). El instalador y el comando <c>migrar</c> conceden
/// estos privilegios tabla por tabla al terminar de migrar; una tabla que una migración crea y que no está aquí hace fallar la prueba de arquitectura.
/// Leer siempre está concedido; Insertar, Actualizar y Borrar solo donde el módulo los usa. <c>NoContrastable</c> marca las tablas que escribe el ORM o un SQL armado con el nombre de la tabla (no se pueden contrastar con el SQL del código).
/// </summary>
public static class TablasDeCompras
{
    public static DeclaracionDeTablas Declaracion { get; } = new("com",
    [
        new("com_compra", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("com_compra_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar | OperacionesDeTabla.Borrar), // Actualizar: la línea base rellena producto_proveedor_id (IT-662, D2).
        new("com_cotizacion_proveedor", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("com_cotizacion_proveedor_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("com_costo_historial", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("com_devolucion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("com_devolucion_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("com_orden", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("com_orden_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar),
        new("com_documento_proveedor", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("com_documento_proveedor_origen", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("com_producto_proveedor", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("com_requisicion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("com_requisicion_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar),
        new("com_recepcion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("com_recepcion_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
    ]);
}
