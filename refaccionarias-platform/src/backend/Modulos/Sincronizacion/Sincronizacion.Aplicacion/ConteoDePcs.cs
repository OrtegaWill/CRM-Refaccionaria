using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// <see cref="IConteoDePcs"/> (SPEC-SYN-004 §5.3, IT-599): las PCs <c>activa</c> y <c>pendiente</c> de las sucursales que da CORE. Solo lee
/// <c>syn_dispositivo</c>, dentro de la transacción de quien llama si la hay.
/// </summary>
public sealed class ConteoDePcs(ComandosSql sql) : IConteoDePcs
{
    public async Task<int> ContarAsync(IReadOnlyCollection<Guid> sucursales, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sucursales);
        if (sucursales.Count == 0)
        {
            return 0;
        }

        var lista = sucursales.Distinct().ToList();
        var marcas = string.Join(", ", lista.Select((_, i) => "@s" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var parametros = lista.Select((s, i) => ("@s" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), (object?)s)).ToArray();
        return (int)await sql.ContarAsync(
            $"SELECT COUNT(*) FROM syn_dispositivo WHERE estado IN ('activa', 'pendiente') AND sucursal_id IN ({marcas})", cancelacion, parametros);
    }
}
