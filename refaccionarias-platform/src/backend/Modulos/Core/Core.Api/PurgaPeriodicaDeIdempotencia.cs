using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Api;

/// <summary>Purga las claves de idempotencia vencidas una vez al día y registra cada ejecución como tarea programada (SPEC-CORE-002 §8).</summary>
internal sealed partial class PurgaPeriodicaDeIdempotencia(
    IServiceScopeFactory alcances, IOptions<OpcionesDePurgaDeIdempotencia> opciones, ILogger<PurgaPeriodicaDeIdempotencia> registro)
    : BackgroundService
{
    public const string Tarea = "core.idempotencia.purga";

    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(Math.Max(opciones.Value.MinutosAntesDeLaPrimeraPurga, 0)), detener);
            using var temporizador = new PeriodicTimer(TimeSpan.FromHours(Math.Max(opciones.Value.HorasEntrePurgas, 1)));
            do
            {
                await using var alcance = alcances.CreateAsyncScope();
                var tareas = alcance.ServiceProvider.GetRequiredService<ITareasProgramadas>();
                var purga = alcance.ServiceProvider.GetRequiredService<PurgarIdempotencia>();
                _ = await tareas.EjecutarAsync(Tarea, async ct => $"{await purga.EjecutarAsync(ct)} claves purgadas", detener);
            }
            while (await temporizador.WaitForNextTickAsync(detener));
        }
        catch (OperationCanceledException)
        {
            // El servidor se detiene.
        }
        catch (Exception ex)
        {
            LogPurgaDetenida(registro, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "La purga periódica de las claves de idempotencia se detuvo.")]
    private static partial void LogPurgaDetenida(ILogger registro, Exception ex);
}
