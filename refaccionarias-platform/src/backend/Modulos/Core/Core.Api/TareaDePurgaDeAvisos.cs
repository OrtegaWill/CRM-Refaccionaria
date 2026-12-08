using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Api;

/// <summary>Corre <c>core.avisos.purgar</c> una vez al día y registra cada ejecución con <see cref="ITareasProgramadas"/> (SPEC-CORE-003 §6.5).</summary>
internal sealed partial class TareaDePurgaDeAvisos(IServiceScopeFactory alcances, IOptions<OpcionesDePurgaDeIdempotencia> opciones, ILogger<TareaDePurgaDeAvisos> registro) : BackgroundService
{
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
                var purga = alcance.ServiceProvider.GetRequiredService<PurgarAvisos>();
                _ = await tareas.EjecutarAsync(PurgarAvisos.Tarea, async ct => $"{await purga.EjecutarAsync(ct)} avisos purgados", detener);
            }
            while (await temporizador.WaitForNextTickAsync(detener));
        }
        catch (OperationCanceledException)
        {
            // El servidor se detiene.
        }
#pragma warning disable CA1031 // La tarea se detiene y se registra; el servidor sigue.
        catch (Exception ex)
        {
            LogPurgaDetenida(registro, ex);
        }
#pragma warning restore CA1031
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "La purga periódica de avisos se detuvo.")]
    private static partial void LogPurgaDetenida(ILogger registro, Exception ex);
}
