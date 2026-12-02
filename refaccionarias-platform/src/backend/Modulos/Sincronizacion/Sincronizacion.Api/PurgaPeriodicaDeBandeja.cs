using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Sincronizacion.Api;

/// <summary>Purga lo ya enviado de la bandeja de salida una vez al día y registra cada ejecución como tarea programada (SPEC-CORE-002 §8).</summary>
internal sealed partial class PurgaPeriodicaDeBandeja(IServiceScopeFactory alcances, IOptions<OpcionesDeBandeja> opciones, ILogger<PurgaPeriodicaDeBandeja> registro)
    : BackgroundService
{
    public const string Tarea = "syn.bandeja.purga";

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
                var purga = alcance.ServiceProvider.GetRequiredService<PurgarBandejaDeSalida>();
                _ = await tareas.EjecutarAsync(Tarea, async ct => $"{await purga.EjecutarAsync(ct)} eventos purgados", detener);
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

    [LoggerMessage(Level = LogLevel.Error, Message = "La purga periódica de la bandeja de salida se detuvo.")]
    private static partial void LogPurgaDetenida(ILogger registro, Exception ex);
}
