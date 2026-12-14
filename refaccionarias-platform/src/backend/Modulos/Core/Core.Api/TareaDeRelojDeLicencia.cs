using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Plataforma.Core.Aplicacion.Licencias;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Api;

/// <summary>
/// Lee el reloj de la licencia cada cierto tiempo (<c>core.licencia.reloj</c>, SPEC-SYN-004 §9.3; IT-599, punto 6), aunque nadie abra la pantalla: así
/// los días operados y la mayor hora vista avanzan. Cada ejecución queda en <see cref="ITareasProgramadas"/>. Solo las organizaciones con licencias guardadas.
/// </summary>
internal sealed partial class TareaDeRelojDeLicencia(IServiceScopeFactory alcances, IOptions<OpcionesDeLicencia> opciones, ILogger<TareaDeRelojDeLicencia> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(Math.Max(opciones.Value.MinutosAntesDeLaPrimeraLectura, 0)), detener);
            using var temporizador = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(opciones.Value.MinutosEntreLecturas, 1)));
            do
            {
                await using var alcance = alcances.CreateAsyncScope();
                var tareas = alcance.ServiceProvider.GetRequiredService<ITareasProgramadas>();
                var consulta = alcance.ServiceProvider.GetRequiredService<ConsultarLicencia>();
                _ = await tareas.EjecutarAsync(ConsultarLicencia.Tarea, async ct => $"{await consulta.LeerRelojDeTodasAsync(ct)} organizaciones", detener);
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
            LogRelojDetenido(registro, ex);
        }
#pragma warning restore CA1031
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "La lectura periódica del reloj de la licencia se detuvo.")]
    private static partial void LogRelojDetenido(ILogger registro, Exception ex);
}
