using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Plataforma.Reportes.Aplicacion;

namespace Plataforma.Reportes.Api;

/// <summary>
/// Genera en segundo plano las exportaciones de reportes y caduca las vencidas (SPEC-REP-001 §6.1 punto 4): revisa cada <c>Reportes:Exportacion:SegundosEntreRevisiones</c> (por omisión 5) y procesa una
/// a la vez. Si el servidor se detiene a media generación, la que quedó «procesando» se retoma al volver. No construye nada si la base aún no está lista.
/// </summary>
internal sealed partial class ProcesadorDeExportaciones(IServiceScopeFactory alcances, IConfiguration configuracion, ILogger<ProcesadorDeExportaciones> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        var espera = TimeSpan.FromSeconds(Math.Max(configuracion.GetValue("Reportes:Exportacion:SegundosEntreRevisiones", 5), 1));
        try
        {
            using var temporizador = new PeriodicTimer(espera);
            do
            {
                try
                {
                    while (!detener.IsCancellationRequested && await HayTrabajoAsync(detener))
                    {
                        await using var alcance = alcances.CreateAsyncScope();
                        var proceso = alcance.ServiceProvider.GetRequiredService<ProcesarExportaciones>();
                        _ = await proceso.CaducarVencidasAsync(detener);
                        if (!await proceso.ProcesarSiguienteAsync(detener))
                        {
                            break;
                        }
                    }
                }
#pragma warning disable CA1031 // Un fallo de una vuelta no detiene el proceso: se registra y se reintenta en la siguiente.
                catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    LogVueltaFallida(registro, ex);
                }
            }
            while (await temporizador.WaitForNextTickAsync(detener));
        }
        catch (OperationCanceledException)
        {
            // El servidor se detiene.
        }
    }

    private async Task<bool> HayTrabajoAsync(CancellationToken cancelacion)
    {
        try
        {
            await using var alcance = alcances.CreateAsyncScope();
            return await alcance.ServiceProvider.GetRequiredService<ProcesarExportaciones>().HayTrabajoAsync(cancelacion);
        }
#pragma warning disable CA1031 // Sin base o sin tabla (el servidor aún migra) simplemente no hay nada en cola.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "El proceso de exportaciones de reportes falló en una vuelta.")]
    private static partial void LogVueltaFallida(ILogger registro, Exception ex);
}
