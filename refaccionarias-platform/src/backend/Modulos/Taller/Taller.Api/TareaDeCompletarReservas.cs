using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Aplicacion;

namespace Plataforma.Taller.Api;

/// <summary>
/// La tarea <c>tal.completar_reservas</c> (SPEC-TAL-003 §6.1 punto 6, «Llega la pieza»; IT-528, OC-14): cada <c>Plataforma:Taller:SegundosEntreReservas</c> (por omisión 60) intenta reservar
/// los faltantes de las órdenes de taller y saca de la espera a las que ya no tienen. Cada vuelta queda en <c>core_tarea_ejecucion</c>. Sin base o sin tablas no hace nada ni ruido (L21);
/// <c>Plataforma:Taller:TareasProgramadas = false</c> la apaga.
/// </summary>
internal sealed partial class TareaDeCompletarReservas(IServiceScopeFactory alcances, IConfiguration configuracion, ILogger<TareaDeCompletarReservas> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        if (string.Equals(configuracion["Plataforma:Taller:TareasProgramadas"], "false", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var segundos = Math.Max(configuracion.GetValue("Plataforma:Taller:SegundosEntreReservas", 60), 1);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(Math.Max(configuracion.GetValue("Plataforma:Taller:SegundosAntesDeLaPrimeraVuelta", 60), 0)), detener);
            using var temporizador = new PeriodicTimer(TimeSpan.FromSeconds(segundos));
            do
            {
                await UnaVueltaAsync(detener);
            }
            while (await temporizador.WaitForNextTickAsync(detener));
        }
        catch (OperationCanceledException)
        {
            // El servidor se detiene.
        }
    }

    private async Task UnaVueltaAsync(CancellationToken detener)
    {
#pragma warning disable CA1031 // Un fallo de una vuelta no detiene el proceso: se registra y se reintenta en la siguiente.
        try
        {
            await using var alcance = alcances.CreateAsyncScope();
            var tareas = alcance.ServiceProvider.GetRequiredService<ITareasProgramadas>();
            var completar = alcance.ServiceProvider.GetRequiredService<CompletarReservas>();
            _ = await tareas.EjecutarAsync(CompletarReservas.Tarea, async ct => $"{await completar.EjecutarAsync(ct)} órdenes cambiaron de estado", detener);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogVueltaFallida(registro, ex);
        }
#pragma warning restore CA1031
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Falló una vuelta de la tarea de reservas del taller; se reintenta en la siguiente.")]
    private static partial void LogVueltaFallida(ILogger logger, Exception ex);
}
