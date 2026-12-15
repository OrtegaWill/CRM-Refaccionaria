using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Sincronizacion.Api;

/// <summary>
/// Tarea del central que concilia las emergencias en <c>conciliando</c> (SPEC-SYN-005 §8; ADR-015 punto 9; IT-683): despierta cada
/// <c>IntervaloSegundos</c> de la aplicación y llama <see cref="ConciliarEmergencia"/> por sucursal; el candado de la aplicación de la sucursal
/// asegura que una sola vuelta la avance. Solo la agrega el central (<see cref="SincronizacionModulo.AgregarAplicacionDelCentral"/>), con el mismo
/// interruptor <c>AplicacionAutomatica</c>; no construye nada si no hay base (L21).
/// </summary>
public sealed partial class TareaDeConciliacionDeEmergencia(
    IServiceScopeFactory alcances, IOptions<OpcionesDeAplicacion> opciones, ILogger<TareaDeConciliacionDeEmergencia> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!opciones.Value.AplicacionAutomatica)
        {
            return;
        }

        try
        {
            var intervalo = TimeSpan.FromSeconds(Math.Max(opciones.Value.IntervaloSegundos, 1));
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(intervalo, stoppingToken);
                try
                {
                    await VueltaAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    LogVueltaFallida(registro, ex);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // El central se detiene.
        }
    }

    private async Task VueltaAsync(CancellationToken detener)
    {
        IReadOnlyList<Guid> sucursales;
        await using (var alcance = alcances.CreateAsyncScope())
        {
            sucursales = await alcance.ServiceProvider.GetRequiredService<ConciliarEmergencia>().SucursalesPorConciliarAsync(detener);
        }

        foreach (var sucursal in sucursales)
        {
            try
            {
                await using var alcance = alcances.CreateAsyncScope();
                _ = await alcance.ServiceProvider.GetRequiredService<ConciliarEmergencia>().EjecutarAsync(sucursal, detener);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Una sucursal que falla (un participante que lanza) no detiene a las demás: el paso se revirtió y se reintenta.
                LogSucursalFallida(registro, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Una vuelta de la conciliación de emergencias falló; se reintenta en la siguiente.")]
    private static partial void LogVueltaFallida(ILogger registro, Exception ex);

    [LoggerMessage(Level = LogLevel.Warning, Message = "La conciliación de la emergencia de una sucursal falló; se reintenta en la siguiente vuelta.")]
    private static partial void LogSucursalFallida(ILogger registro, Exception ex);
}
