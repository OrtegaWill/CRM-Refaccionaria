using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Aplicacion;

namespace Plataforma.Crm.Api;

/// <summary>
/// La tarea programada de CRM (SPEC-CRM-001 §6.1 punto 7): corre al minuto de arrancar y cada <c>Plataforma:Crm:MinutosEntreVueltas</c> (por omisión 60) y registra su resultado en
/// <c>core_tarea_ejecucion</c>. Sin base o sin tablas no hace nada ni ruido (L21); <c>Plataforma:Crm:TareasProgramadas = false</c> la apaga.
/// </summary>
internal sealed partial class TareaDeRecordatoriosDeCrm(IServiceScopeFactory alcances, IConfiguration configuracion, ILogger<TareaDeRecordatoriosDeCrm> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        if (string.Equals(configuracion["Plataforma:Crm:TareasProgramadas"], "false", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var minutos = Math.Max(configuracion.GetValue("Plataforma:Crm:MinutosEntreVueltas", 60), 1);
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(Math.Max(configuracion.GetValue("Plataforma:Crm:MinutosAntesDeLaPrimeraVuelta", 1), 0)), detener);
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
            var revisar = alcance.ServiceProvider.GetRequiredService<RevisarTareasDeCrm>();
            _ = await tareas.EjecutarAsync(RevisarTareasDeCrm.Tarea, ct => revisar.EjecutarAsync(ct)!, detener);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogVueltaFallida(registro, ex);
        }
#pragma warning restore CA1031
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Falló una vuelta de recordatorios de CRM; se reintenta en la siguiente.")]
    private static partial void LogVueltaFallida(ILogger logger, Exception ex);
}
