using Plataforma.Compartido.Datos;

namespace Plataforma.Reportes.Contratos;

/// <summary>
/// Tablas del módulo REP y lo que la cuenta de operar puede hacer en cada una (IT-055, modelo-fisico.md §6). REP solo escribe sus exportaciones: la fila de cada una (se inserta
/// y cambia de estado; nunca se borra, al caducar se conserva) y el cupo por persona, cuya fila se crea y se bloquea con una actualización sin cambio de valor.
/// Lo demás lo lee por los contratos de cada módulo.
/// </summary>
public static class TablasDeReportes
{
    public static DeclaracionDeTablas Declaracion { get; } = new("rep",
    [
        new("rep_exportacion", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
        new("rep_exportacion_cupo", OperacionesDeTabla.Leer | OperacionesDeTabla.Insertar | OperacionesDeTabla.Actualizar),
    ]);
}
