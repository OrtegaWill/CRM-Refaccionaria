using Plataforma.Compartido.Datos;

namespace Plataforma.Finanzas.Contratos;

/// <summary>
/// Tablas del módulo FIN y lo que la cuenta de operar puede hacer en cada una (IT-055, modelo-fisico.md §6). El instalador y el comando <c>migrar</c> conceden
/// estos privilegios tabla por tabla al terminar de migrar; una tabla que una migración crea y que no está aquí hace fallar la prueba de arquitectura.
/// Leer siempre está concedido; Insertar, Actualizar y Borrar solo donde el módulo los usa. <c>NoContrastable</c> marca las tablas que escribe el ORM o un SQL armado con el nombre de la tabla (no se pueden contrastar con el SQL del código).
/// </summary>
public static class TablasDeFinanzas
{
    public static DeclaracionDeTablas Declaracion { get; } = new("fin",
    [
        new("fin_abono", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("fin_abono_aplicacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("fin_cliente_candado", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("fin_devolucion_de_abono", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("fin_documento_cobrar", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("fin_linea_credito", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("fin_documento_pagar", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("fin_pago_proveedor", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("fin_pago_proveedor_aplicacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("fin_proveedor_candado", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("fin_saldo_favor_proveedor", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("fin_saldo_favor_proveedor_aplicacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("fin_saldo_favor", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("fin_saldo_favor_aplicacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("fin_saldo_inicial_carga", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("fin_saldo_inicial_partida", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("fin_saldo_inicial_reversa_operacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("fin_verificacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
    ]);
}
