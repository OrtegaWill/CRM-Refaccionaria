using Plataforma.Compartido.Datos;

namespace Plataforma.Inventarios.Contratos;
/// <summary>
/// Tablas del módulo INV y lo que la cuenta de operar puede hacer en cada una (IT-055, modelo-fisico.md §6). El instalador y el comando <c>migrar</c> conceden
/// estos privilegios tabla por tabla al terminar de migrar; una tabla que una migración crea y que no está aquí hace fallar la prueba de arquitectura.
/// Leer siempre está concedido; Insertar, Actualizar y Borrar solo donde el módulo los usa. <c>NoContrastable</c> marca las tablas que escribe el ORM o un SQL armado con el nombre de la tabla (no se pueden contrastar con el SQL del código).
/// Las tablas de la red de sucursales que aún ningún código escribe (IT-452, inv/0006) solo conceden Leer: la regla de arquitectura exige que lo concedido lo use algún SQL, así que IN2 a IN5 amplían cada una con el código que la escribe.
/// inv_movimiento es de solo inserción (BR-INV-001, modelo-fisico.md §6): un error se compensa con otro movimiento.
/// </summary>
public static class TablasDeInventarios
{
    public static DeclaracionDeTablas Declaracion { get; } = new("inv",
    [
        new("inv_ajuste", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_ajuste_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_almacen", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_conteo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_conteo_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_costo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_existencia_publicada", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_existencia_red", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_movimiento", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("inv_negativo_pendiente", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_producto_almacen", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_recepcion_red", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("inv_recepcion_red_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("inv_reserva", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_saldo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_solicitud_red", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_solicitud_red_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("inv_solicitud_red_recibida", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_solicitud_red_recibida_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("inv_traspaso", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_traspaso_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_traspaso_entrante", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_traspaso_entrante_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_ubicacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("inv_verificacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
    ]);
}
