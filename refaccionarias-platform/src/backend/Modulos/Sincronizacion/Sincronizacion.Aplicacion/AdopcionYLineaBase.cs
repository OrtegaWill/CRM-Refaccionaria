using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Responde a CORE si el central aceptó la línea base de una sucursal adoptada (SPEC-SYN-002 §8.6 paso 5; IT-727c). Enlazar no basta: solo una línea
/// base <c>aceptada</c> abre la edición de la empresa y la sucursal en el portal. Lee en la transacción de la operación si hay una.
/// </summary>
public sealed class LineaBaseDeAdopcion(ComandosSql sql) : ILineaBaseDeAdopcion
{
    public async Task<bool> AceptadaAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM syn_linea_base WHERE sucursal_id = @s AND empresa_id = @e AND estado = 'aceptada'", cancelacion, ("@s", sucursalId), ("@e", empresaId)) > 0;
}
