using Plataforma.Compartido.Datos;

namespace Plataforma.Crm.Contratos;

/// <summary>
/// Tablas del módulo CRM y lo que la cuenta de operar puede hacer en cada una (IT-055, modelo-fisico.md §6; SPEC-CRM-001 §6.1 punto 4). La interacción no se edita ni se
/// borra; la tarea no se borra. Ninguna admite <c>Borrar</c>.
/// </summary>
public static class TablasDeCrm
{
    public static DeclaracionDeTablas Declaracion { get; } = new("crm",
    [
        new("crm_interaccion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("crm_tarea", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("crm_etapa", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("crm_oportunidad", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("crm_oportunidad_historial", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar),
        new("crm_segmento", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("crm_prospecto_dato", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
    ]);
}
