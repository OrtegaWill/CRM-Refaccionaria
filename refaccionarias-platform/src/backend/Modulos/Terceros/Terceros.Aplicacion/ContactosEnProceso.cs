using Plataforma.Compartido.Datos;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Terceros.Aplicacion;

/// <summary>Implementa <see cref="IContactos"/> sobre <c>ter_contacto</c>: solo lectura, de la empresa que se pide.</summary>
public sealed class ContactosEnProceso(ComandosSql sql) : IContactos
{
    public async Task<IReadOnlyDictionary<Guid, ContactoResumen>> ObtenerAsync(Guid empresaId, IReadOnlyCollection<Guid> contactoIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contactoIds);
        var resultado = new Dictionary<Guid, ContactoResumen>();
        foreach (var lote in contactoIds.Distinct().Chunk(200))
        {
            var nombres = Utiles.ListaDeParametros("@p", lote.Length);
            var parametros = Utiles.Parametros("@p", lote).Concat([("@e", (object?)empresaId)]).ToArray();
            foreach (var c in await sql.ListarAsync(
                $"SELECT id, tercero_id, nombre, activo FROM ter_contacto WHERE empresa_id = @e AND id IN ({nombres})",
                l => new ContactoResumen(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetBoolean(3)), cancelacion, parametros))
            {
                resultado[c.Id] = c;
            }
        }

        return resultado;
    }
}
