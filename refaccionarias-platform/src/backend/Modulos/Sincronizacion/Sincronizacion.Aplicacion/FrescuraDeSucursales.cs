using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>SYN implementa el contrato de frescura de CORE sobre <see cref="ConsultarEstadoDeSucursales"/> (IT-761): sin consultas ni umbrales nuevos.</summary>
public sealed class FrescuraDeSucursales(ConsultarEstadoDeSucursales estados) : IFrescuraDeSucursales
{
    public async Task<IReadOnlyList<FrescuraDeSucursalDto>> ConsultarAsync(Guid empresaId, IReadOnlyList<Guid> sucursalIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sucursalIds);
        if (sucursalIds.Count == 0)
        {
            return [];
        }

        var filas = await estados.EjecutarAsync([.. sucursalIds.Select(s => (empresaId, s, string.Empty))], cancelacion);
        return [.. filas.Select(f => new FrescuraDeSucursalDto(f.SucursalId, f.AplicadoHasta, f.UltimaLlamada, f.Estado))];
    }
}
