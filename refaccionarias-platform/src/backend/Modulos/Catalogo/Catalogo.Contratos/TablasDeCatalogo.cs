using Plataforma.Compartido.Datos;

namespace Plataforma.Catalogo.Contratos;

/// <summary>
/// Tablas del módulo CAT y lo que la cuenta de operar puede hacer en cada una (IT-055, modelo-fisico.md §6). El instalador y el comando <c>migrar</c> conceden
/// estos privilegios tabla por tabla al terminar de migrar; una tabla que una migración crea y que no está aquí hace fallar la prueba de arquitectura.
/// Leer siempre está concedido; Insertar, Actualizar y Borrar solo donde el módulo los usa. <c>NoContrastable</c> marca las tablas que escribe el ORM o un SQL armado con el nombre de la tabla (no se pueden contrastar con el SQL del código).
/// </summary>
public static class TablasDeCatalogo
{
    public static DeclaracionDeTablas Declaracion { get; } = new("cat",
    [
        new("cat_categoria", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("cat_codigo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar),
        new("cat_concepto", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("cat_concepto_impuesto", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar),
        new("cat_conversion_unidad", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar),
        new("cat_equivalencia", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("cat_importacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("cat_impuesto", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("cat_lista_precio", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("cat_marca", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("cat_margen_minimo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("cat_politica_precio_sucursal", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("cat_precio", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("cat_precio_sucursal", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("cat_producto_detalle", OperacionesDeTabla.Leer),
        new("cat_servicio_detalle", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("cat_unidad_medida", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
    ]);
}
