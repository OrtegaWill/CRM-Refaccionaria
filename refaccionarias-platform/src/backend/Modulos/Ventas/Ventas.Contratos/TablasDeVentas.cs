using Plataforma.Compartido.Datos;

namespace Plataforma.Ventas.Contratos;

/// <summary>
/// Tablas del módulo VEN y lo que la cuenta de operar puede hacer en cada una (IT-055, modelo-fisico.md §6). El instalador y el comando <c>migrar</c> conceden
/// estos privilegios tabla por tabla al terminar de migrar; una tabla que una migración crea y que no está aquí hace fallar la prueba de arquitectura.
/// Leer siempre está concedido; Insertar, Actualizar y Borrar solo donde el módulo los usa. <c>NoContrastable</c> marca las tablas que escribe el ORM o un SQL armado con el nombre de la tabla (no se pueden contrastar con el SQL del código).
/// </summary>
public static class TablasDeVentas
{
    public static DeclaracionDeTablas Declaracion { get; } = new("ven",
    [
        new("ven_cotizacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("ven_cotizacion_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar | OperacionesDeTabla.Borrar),
        new("ven_cotizacion_linea_autorizacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar),
        new("ven_cotizacion_linea_impuesto", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar),
        new("ven_documento", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("ven_cancelacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("ven_devolucion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        // Actualizar: solo version y actualizado_en/por al aplicar, regresar o devolver; el saldo se deriva de las aplicaciones (IT-084).
        new("ven_anticipo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("ven_anticipo_aplicacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("ven_devolucion_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("ven_devolucion_linea_impuesto", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        // Actualizar: solo el acumulado cantidad_devuelta que suma DevolverVenta; el resto de la línea se conserva (BR-VEN-007).
        new("ven_documento_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("ven_documento_linea_autorizacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("ven_documento_linea_impuesto", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("ven_documento_pago_aplicado", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("ven_regla_descuento", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
    ]);
}
