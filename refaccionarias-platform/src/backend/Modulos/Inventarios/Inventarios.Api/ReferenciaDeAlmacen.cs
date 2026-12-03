using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Inventarios.Api;

/// <summary>Los almacenes a los que puede apuntar un parámetro (IT-062, clave <c>inv.almacen</c>): activos, de la empresa y de la sucursal de la sesión. Otra empresa u otra sucursal no existe para quien pregunta.</summary>
public sealed class ReferenciaDeAlmacen(ComandosSql sql) : IReferenciaDeParametro
{
    public string Clave => "inv.almacen";

    public async Task<bool> ExisteActivoAsync(Guid empresaId, Guid sucursalId, Guid id, CancellationToken cancelacion) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM inv_almacen WHERE id = @id AND empresa_id = @e AND activo = 1 AND (@s IS NULL OR sucursal_id = @s)", cancelacion,
            ("@id", id), ("@e", empresaId), ("@s", sucursalId == Guid.Empty ? null : sucursalId)) > 0;

    public async Task<IReadOnlyList<OpcionDeReferencia>> ListarAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion) =>
        await sql.ListarAsync(
            "SELECT id, CONCAT(nombre, ' (', clave, ')') FROM inv_almacen WHERE empresa_id = @e AND activo = 1 AND (@s IS NULL OR sucursal_id = @s) ORDER BY nombre, id",
            l => new OpcionDeReferencia(l.GetGuid(0), l.GetString(1)), cancelacion, ("@e", empresaId), ("@s", sucursalId == Guid.Empty ? null : sucursalId));
}
