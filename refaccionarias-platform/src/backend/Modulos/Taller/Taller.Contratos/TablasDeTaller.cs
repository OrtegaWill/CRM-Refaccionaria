using Plataforma.Compartido.Datos;

namespace Plataforma.Taller.Contratos;

/// <summary>
/// Tablas del módulo TAL y lo que la cuenta de operar puede hacer en cada una (NFR-PRO-04, modelo-fisico.md §6; SPEC-TAL-001 §4 y §6.1 punto 3). Las de esta
/// iteración son las de <c>tal/0001</c>; las de presupuesto, técnicos y actividades las agregan sus iteraciones. Leer siempre está concedido. Mientras ninguna ruta
/// escriba, las operaciones de escritura van como <c>NoContrastable</c>: cada iteración que escriba las contrasta con su SQL. <c>tal_orden_evento</c> es de solo inserción.
/// </summary>
public static class TablasDeTaller
{
    private const OperacionesDeTabla LIA = OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar;

    public static DeclaracionDeTablas Declaracion { get; } = new("tal",
    [
        new("tal_orden", LIA, NoContrastable: true),
        new("tal_orden_evento", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar, NoContrastable: true), // solo inserción: la bitácora de la orden no se edita ni se borra
        new("tal_recepcion", LIA, NoContrastable: true),
        new("tal_verificacion_respuesta", LIA, NoContrastable: true),
        new("tal_pertenencia", LIA, NoContrastable: true),
        new("tal_recepcion_borrador", LIA | OperacionesDeTabla.Borrar, NoContrastable: true), // el único borrado físico del módulo: se purga a los 30 días (T6)
        new("tal_cita", LIA, NoContrastable: true),
        new("tal_lista_verificacion", LIA, NoContrastable: true),
        new("tal_lista_verificacion_punto", LIA, NoContrastable: true),
        new("tal_recepcion_campo", LIA, NoContrastable: true),
    ]);
}
