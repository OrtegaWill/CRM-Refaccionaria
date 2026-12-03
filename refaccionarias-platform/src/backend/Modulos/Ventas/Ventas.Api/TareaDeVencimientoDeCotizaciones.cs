using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Aplicacion;

namespace Plataforma.Ventas.Api;

/// <summary>
/// La tarea diaria de vencimiento de cotizaciones (SPEC-VEN-002 §5.1): cada <c>Plataforma:Ventas:MinutosEntreVencimientos</c> (por omisión 1440) pasa a vencida toda cotización abierta
/// fuera de vigencia. Cada ejecución queda en <c>core_tarea_ejecucion</c>. Sin base o sin tablas no hace nada ni ruido (L21); <c>Plataforma:Ventas:TareasProgramadas = false</c> la apaga.
/// </summary>
internal sealed partial class TareaDeVencimientoDeCotizaciones(IServiceScopeFactory alcances, IConfiguration configuracion, ILogger<TareaDeVencimientoDeCotizaciones> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        if (string.Equals(configuracion["Plataforma:Ventas:TareasProgramadas"], "false", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var minutos = Math.Max(configuracion.GetValue("Plataforma:Ventas:MinutosEntreVencimientos", 1440), 1);
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(Math.Max(configuracion.GetValue("Plataforma:Ventas:MinutosAntesDeLaPrimeraVuelta", 1), 0)), detener);
            using var temporizador = new PeriodicTimer(TimeSpan.FromMinutes(minutos));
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
            var vencer = alcance.ServiceProvider.GetRequiredService<VencerCotizaciones>();
            _ = await tareas.EjecutarAsync(VencerCotizaciones.Tarea, async ct => $"{await vencer.EjecutarAsync(ct)} cotizaciones vencidas", detener);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogVueltaFallida(registro, ex);
        }
#pragma warning restore CA1031
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Falló una vuelta de vencimiento de cotizaciones; se reintenta en la siguiente.")]
    private static partial void LogVueltaFallida(ILogger logger, Exception ex);
}
