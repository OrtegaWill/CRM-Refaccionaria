namespace Plataforma.Core.Contratos;

/// <summary>
/// Un módulo dice si un equipo tiene un turno de caja abierto en una sucursal (SPEC-SYN-001, enmienda DEC-314 §6.6; ADR-018; IT-858). SYN lo pregunta antes de
/// reasignar un equipo a otra sucursal y no lee las tablas de POS: POS lo implementa. Si POS no está registrado, no hay turnos que impidan la reasignación.
/// Empresa y sucursal salen de quien pregunta (la sesión o la orden del central), nunca del cuerpo. La implementación debe esperar a las transacciones que
/// en ese momento estén abriendo o reabriendo un turno, y no dar por cerrado lo que aún no se confirma.
/// </summary>
public interface ITurnoAbiertoDelEquipo
{
    /// <returns>Verdadero si en esa empresa y sucursal hay un turno abierto en la caja asignada al equipo o abierto desde él.</returns>
    Task<bool> TieneTurnoAbiertoAsync(Guid empresaId, Guid sucursalId, Guid dispositivoId, CancellationToken cancelacion);
}
