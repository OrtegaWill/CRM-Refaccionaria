using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary>
/// Responde a SYN si el equipo tiene un turno abierto en la sucursal (SPEC-SYN-001, enmienda DEC-314 §6.6; IT-858): el de la caja que tiene asignada
/// (<c>pos_caja.pc_id</c>) o el que se abrió desde él (<c>pos_turno.dispositivo_id</c>). Cualquiera de los dos impide reasignarlo. La lectura es con bloqueo
/// compartido solo sobre el turno: bajo READ COMMITTED espera a una apertura o reapertura sin confirmar y la ve al confirmarse. No bloquea la caja.
/// </summary>
public sealed class TurnoAbiertoDelEquipo(ComandosSql sql) : ITurnoAbiertoDelEquipo
{
    public async Task<bool> TieneTurnoAbiertoAsync(Guid empresaId, Guid sucursalId, Guid dispositivoId, CancellationToken cancelacion) =>
        (await sql.ListarAsync(
            "SELECT t.id FROM pos_turno t JOIN pos_caja c ON c.id = t.caja_id AND c.empresa_id = t.empresa_id AND c.sucursal_id = t.sucursal_id " +
            "WHERE t.empresa_id = @e AND t.sucursal_id = @s AND t.estado = 'abierto' AND (c.pc_id = @d OR t.dispositivo_id = @d) FOR SHARE OF t",
            l => l.GetGuid(0), cancelacion, ("@e", empresaId), ("@s", sucursalId), ("@d", dispositivoId))).Count > 0;
}
