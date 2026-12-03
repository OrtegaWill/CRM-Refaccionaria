using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// La empresa tiene operación fechada si tiene algún documento de venta (IT-059; SPEC-REP-001 §6.1). Cuenta cualquier estado: una venta cancelada también cayó en un día.
/// Solo mira <c>ven_documento</c>, la tabla de este módulo.
/// </summary>
public sealed class OperacionFechadaDeVentas(ComandosSql sql) : IOperacionFechadaDeLaEmpresa
{
    public async Task<bool> TieneOperacionFechadaAsync(Guid empresaId, CancellationToken cancelacion) =>
        await sql.ContarAsync("SELECT COUNT(*) FROM (SELECT 1 FROM ven_documento WHERE empresa_id = @e LIMIT 1) d", cancelacion, ("@e", empresaId)) > 0;
}
