using Plataforma.Compartido.Datos;

namespace Plataforma.Taller.Contratos;

/// <summary>
/// Tablas del módulo TAL y lo que la cuenta de operar puede hacer en cada una (NFR-PRO-04, modelo-fisico.md §6; SPEC-TAL-001 §4 y §6.1 punto 3). Las de esta
/// iteración son las de <c>tal/0001</c>; las de presupuesto, técnicos y actividades las agregan sus iteraciones. Leer siempre está concedido. OC-07 contrasta con su SQL las que escribe; <c>tal_cita</c> sigue como <c>NoContrastable</c> hasta OC-21. <c>tal_orden_evento</c> es de solo inserción.
/// </summary>
public static class TablasDeTaller
{
    private const OperacionesDeTabla LIA = OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar;

    public static DeclaracionDeTablas Declaracion { get; } = new("tal",
    [
        new("tal_orden", LIA),
        new("tal_orden_evento", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar), // solo inserción: la bitácora de la orden no se edita ni se borra
        new("tal_recepcion", LIA),
        new("tal_verificacion_respuesta", LIA),
        new("tal_pertenencia", LIA),
        new("tal_recepcion_borrador", LIA | OperacionesDeTabla.Borrar), // el único borrado físico del módulo: se purga a los 30 días (T6)
        new("tal_cita", LIA, NoContrastable: true),
        new("tal_lista_verificacion", LIA),
        new("tal_lista_verificacion_punto", LIA),
        new("tal_recepcion_campo", LIA),
        new("tal_tecnico", LIA), // IT-399 (OC-08)
        new("tal_bahia", LIA),
        new("tal_asignacion", LIA), // solo se actualizan hasta, motivo_cambio y la versión (SPEC-TAL-003 §6.1 punto 3)
        new("tal_hallazgo", LIA), // IT-498 (OC-09)
        new("tal_presupuesto", LIA),
        new("tal_orden_linea", LIA),
        // Copias del presupuesto enviado (las escribe OC-10, IT-508) y autorización del cliente (OC-11, IT-519): solo inserción (SPEC-TAL-002 §9).
        new("tal_presupuesto_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("tal_presupuesto_linea_impuesto", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("tal_presupuesto_linea_autorizacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("tal_autorizacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("tal_autorizacion_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("tal_linea_surtido", LIA), // IT-523 (OC-12): la solicitud de surtido
        new("tal_entrega_refaccion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar), // solo inserción: una entrega se compensa con una devolución, nunca se edita
        new("tal_sustitucion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar), // IT-528 (OC-14): solo inserción
        new("tal_sustitucion_impuesto", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("tal_actividad", LIA), // IT-530 (OC-15): actividades del trabajo y sus tramos de tiempo
        new("tal_actividad_tramo", LIA),
        new("tal_consumo_no_cobrado", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar), // IT-531 (OC-16): solo inserción; lo clasificado para cancelar
        new("tal_control_calidad", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar), // IT-536 (OC-17): solo inserción; una ronda no se edita
        new("tal_control_calidad_prueba", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("tal_cierre", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar), // IT-538 (OC-18); Actualizar solo el estado (vigente a reemplazado, IT-539)
        new("tal_cierre_linea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar), // solo inserción
        new("tal_entrega", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar), // IT-553 (OC-19a): solo inserción; una entrega por orden
        new("tal_garantia", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar), // solo inserción
    ]);
}
