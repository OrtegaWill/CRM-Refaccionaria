using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Api;

/// <summary>Las listas de precios a las que puede apuntar un parámetro (IT-062, clave <c>cat.lista_precio</c>): activas y de la empresa. Una de otra empresa no existe para quien pregunta.</summary>
public sealed class ReferenciaDeListaDePrecio(ComandosSql sql) : IReferenciaDeParametro
{
    public string Clave => "cat.lista_precio";

    public async Task<bool> ExisteActivoAsync(Guid empresaId, Guid sucursalId, Guid id, CancellationToken cancelacion) =>
        await sql.ContarAsync("SELECT COUNT(*) FROM cat_lista_precio WHERE id = @id AND empresa_id = @e AND activa = 1", cancelacion, ("@id", id), ("@e", empresaId)) > 0;

    public async Task<IReadOnlyList<OpcionDeReferencia>> ListarAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion) =>
        await sql.ListarAsync(
            "SELECT id, CONCAT(nombre, ' (', clave, ')') FROM cat_lista_precio WHERE empresa_id = @e AND activa = 1 ORDER BY nombre, id",
            l => new OpcionDeReferencia(l.GetGuid(0), l.GetString(1)), cancelacion, ("@e", empresaId));
}
