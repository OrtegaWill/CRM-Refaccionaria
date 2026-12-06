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
    ]);
}
