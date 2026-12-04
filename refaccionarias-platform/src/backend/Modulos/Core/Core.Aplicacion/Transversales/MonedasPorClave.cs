using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>Implementa <see cref="IMonedasPorClave"/>.</summary>
public sealed class MonedasPorClave(ComandosSql sql) : IMonedasPorClave
{
    public async Task<IReadOnlyDictionary<string, Guid>> ActivasPorClaveAsync(Guid empresaId, IReadOnlyCollection<string> claves, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(claves);
        var resultado = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var lote in claves.Distinct(StringComparer.Ordinal).Chunk(500))
        {
            var marcas = string.Join(", ", lote.Select((_, i) => "@c" + i));
            (string, object?)[] parametros = [("@e", empresaId), .. lote.Select((c, i) => ("@c" + i, (object?)c))];
            // Las generales primero, para que la de la empresa las reemplace.
            foreach (var (clave, id) in await sql.ListarAsync(
                $"SELECT clave, id FROM core_moneda WHERE (empresa_id IS NULL OR empresa_id = @e) AND activo = 1 AND clave IN ({marcas}) ORDER BY empresa_id IS NOT NULL",
                l => (l.GetString(0), l.GetGuid(1)), cancelacion, parametros))
            {
                resultado[clave] = id;
            }
        }

        return resultado;
    }
}
