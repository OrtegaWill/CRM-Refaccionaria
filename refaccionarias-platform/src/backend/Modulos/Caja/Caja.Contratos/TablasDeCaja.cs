using Plataforma.Compartido.Datos;

namespace Plataforma.Caja.Contratos;

/// <summary>
/// Tablas del módulo POS y lo que la cuenta de operar puede hacer en cada una (IT-055, modelo-fisico.md §6). El instalador y el comando <c>migrar</c> conceden
/// estos privilegios tabla por tabla al terminar de migrar; una tabla que una migración crea y que no está aquí hace fallar la prueba de arquitectura.
/// Leer siempre está concedido; Insertar, Actualizar y Borrar solo donde el módulo los usa. <c>NoContrastable</c> marca las tablas que escribe el ORM o un SQL armado con el nombre de la tabla (no se pueden contrastar con el SQL del código).
/// </summary>
public static class TablasDeCaja
{
    public static DeclaracionDeTablas Declaracion { get; } = new("pos",
    [
        new("pos_abono_cobrado", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("pos_anticipo_cobrado", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("pos_caja", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("pos_corte", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("pos_corte_forma", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("pos_corte_intento", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("pos_movimiento_caja", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("pos_pago", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("pos_turno", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("pos_venta_espera", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Borrar),
    ]);
}
