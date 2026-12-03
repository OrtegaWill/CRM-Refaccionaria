using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Inventarios.Api;

/// <summary>
/// Los almacenes a los que puede apuntar un parámetro (IT-062): activos, de un tipo, de la empresa y de la sucursal de la sesión. Otra empresa u otra
/// sucursal no existe para quien pregunta. El tipo sale de la clave que declara la definición, nunca del cliente.
/// </summary>
public abstract class ReferenciaDeAlmacenPorTipo(ComandosSql sql, string tipo) : IReferenciaDeParametro
{
    public abstract string Clave { get; }

    public async Task<bool> ExisteActivoAsync(Guid empresaId, Guid sucursalId, Guid id, CancellationToken cancelacion) =>
        await sql.ContarAsync(
            "SELECT COUNT(*) FROM inv_almacen WHERE id = @id AND empresa_id = @e AND activo = 1 AND tipo = @t AND (@s IS NULL OR sucursal_id = @s)", cancelacion,
            ("@id", id), ("@e", empresaId), ("@t", tipo), ("@s", sucursalId == Guid.Empty ? null : sucursalId)) > 0;

    public async Task<IReadOnlyList<OpcionDeReferencia>> ListarAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion) =>
        await sql.ListarAsync(
            "SELECT id, CONCAT(nombre, ' (', clave, ')') FROM inv_almacen WHERE empresa_id = @e AND activo = 1 AND tipo = @t AND (@s IS NULL OR sucursal_id = @s) ORDER BY nombre, id",
            l => new OpcionDeReferencia(l.GetGuid(0), l.GetString(1)), cancelacion, ("@e", empresaId), ("@t", tipo), ("@s", sucursalId == Guid.Empty ? null : sucursalId));
}

/// <summary>El almacén del que se vende (clave <c>inv.almacen</c>): solo vendibles.</summary>
public sealed class ReferenciaDeAlmacen(ComandosSql sql) : ReferenciaDeAlmacenPorTipo(sql, "vendible")
{
    public override string Clave => "inv.almacen";
}

/// <summary>El almacén de lo devuelto o dañado (clave <c>inv.almacen_no_vendible</c>): solo no vendibles.</summary>
public sealed class ReferenciaDeAlmacenNoVendible(ComandosSql sql) : ReferenciaDeAlmacenPorTipo(sql, "no_vendible")
{
    public override string Clave => "inv.almacen_no_vendible";
}
