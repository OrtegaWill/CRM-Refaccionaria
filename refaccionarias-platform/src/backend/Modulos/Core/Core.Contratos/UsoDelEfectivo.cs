namespace Plataforma.Core.Contratos;

/// <summary>
/// Un módulo dice si hoy la empresa tiene turnos de caja abiertos, que impiden desactivar una forma de pago de tipo efectivo (DEC-173; SPEC-POS-001). CORE no
/// lee tablas de otro módulo: pregunta por este contrato dentro de la misma transacción que desactiva. La implementación debe esperar a las transacciones que
/// en ese momento estén abriendo o reabriendo un turno, y no dar por cerrado lo que aún no se confirma.
/// </summary>
public interface ITurnosConEfectivoAbiertos
{
    Task<bool> HayTurnosAbiertosAsync(Guid empresaId, CancellationToken cancelacion);
}
