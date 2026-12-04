using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary>
/// Responde a CORE si la empresa tiene algún turno abierto, en cualquiera de sus sucursales (DEC-173, DEC-175): la forma de pago es de la empresa. La lectura es con bloqueo
/// compartido: bajo READ COMMITTED espera a una apertura o reapertura sin confirmar y la ve al confirmarse. Solo lee; no bloquea la forma de pago ni la caja.
/// </summary>
public sealed class TurnosAbiertosDeLaEmpresa(ComandosSql sql) : ITurnosConEfectivoAbiertos
{
    public async Task<bool> HayTurnosAbiertosAsync(Guid empresaId, CancellationToken cancelacion) =>
        (await sql.ListarAsync(
            "SELECT id FROM pos_turno WHERE empresa_id = @e AND estado = 'abierto' FOR SHARE", l => l.GetGuid(0), cancelacion, ("@e", empresaId))).Count > 0;
}
