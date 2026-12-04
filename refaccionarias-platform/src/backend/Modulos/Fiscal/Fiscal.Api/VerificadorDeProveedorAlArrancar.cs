using Microsoft.Extensions.Hosting;
using Plataforma.Fiscal.Aplicacion.Proveedores;

namespace Plataforma.Fiscal.Api;

/// <summary>El arranque se detuvo por un candado del simulador del proveedor de timbrado.</summary>
public sealed class ArranqueFiscalInvalidoException(IReadOnlyList<string> problemas)
    : InvalidOperationException("El arranque se detuvo: " + string.Join(" | ", problemas))
{
    public IReadOnlyList<string> Problemas { get; } = problemas;
}

/// <summary>
/// Candado 2 del simulador (SPEC-FIS-001 §6.1 punto 8), con el patrón de <c>VerificadorDeDispositivoAlArrancar</c>: fuera de <c>Development</c> y <c>Pruebas</c>, un
/// <see cref="IProveedorTimbrado"/> de desarrollo registrado impide arrancar.
/// </summary>
internal sealed class VerificadorDeProveedorAlArrancar(IEnumerable<IProveedorTimbrado> proveedores, IHostEnvironment entorno) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var problemas = VerificacionDeProveedores.Problemas(proveedores, entorno.EnvironmentName);
        return problemas.Count > 0 ? throw new ArranqueFiscalInvalidoException(problemas) : Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
