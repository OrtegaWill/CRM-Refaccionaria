using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Api;

/// <summary>
/// Al arrancar comprueba que SYN registró el puerto de PC de la sucursal (DEC-164). SYN es obligatorio: si falta, el arranque falla
/// en lugar de aceptar cualquier PC al crear o cambiar una caja.
/// </summary>
internal sealed class VerificacionDeArranqueDeCaja(IServiceProviderIsService servicios) : IHostedService
{
    public Task StartAsync(CancellationToken cancelacion) =>
        servicios.IsService(typeof(IDispositivoDeLaSucursal))
            ? Task.CompletedTask
            : throw new InvalidOperationException("POS necesita SYN: no hay implementación de IDispositivoDeLaSucursal (DEC-164).");

    public Task StopAsync(CancellationToken cancelacion) => Task.CompletedTask;
}
