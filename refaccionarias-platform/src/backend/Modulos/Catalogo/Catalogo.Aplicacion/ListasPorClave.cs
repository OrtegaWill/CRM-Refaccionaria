using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Datos;

namespace Plataforma.Catalogo.Aplicacion;

/// <summary>Implementa <see cref="IListasPrecioPorClave"/>.</summary>
public sealed class ListasPorClave(ComandosSql sql) : IListasPrecioPorClave
{
    public async Task<IReadOnlyDictionary<string, Guid>> ActivasPorClaveAsync(Guid empresaId, IReadOnlyCollection<string> claves, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(claves);
        var resultado = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var lote in claves.Distinct(StringComparer.Ordinal).Chunk(500))
        {
            var marcas = string.Join(", ", lote.Select((_, i) => "@c" + i));
            (string, object?)[] parametros = [("@e", empresaId), .. lote.Select((c, i) => ("@c" + i, (object?)c))];
            foreach (var (clave, id) in await sql.ListarAsync(
                $"SELECT clave, id FROM cat_lista_precio WHERE empresa_id = @e AND activa = 1 AND clave IN ({marcas})", l => (l.GetString(0), l.GetGuid(1)), cancelacion, parametros))
            {
                resultado[clave] = id;
            }
        }

        return resultado;
    }
}
