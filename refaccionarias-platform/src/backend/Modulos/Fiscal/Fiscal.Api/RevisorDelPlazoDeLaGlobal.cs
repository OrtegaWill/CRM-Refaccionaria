using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Globales;

namespace Plataforma.Fiscal.Api;

/// <summary>Cada hora revisa el plazo de la global, la cola y el certificado, y lo deja en la bitácora de tareas (SPEC-FIS-001 §6.1 puntos 8 y 12). <c>Plataforma:Fiscal:TareasProgramadas = false</c> lo apaga.</summary>
internal sealed partial class RevisorDelPlazoDeLaGlobal(IServiceScopeFactory alcances, IConfiguration configuracion, ILogger<RevisorDelPlazoDeLaGlobal> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        if (!configuracion.GetValue(ProcesadorDeLaColaFiscal.ClaveEncendido, true))
        {
            return;
        }

        var minutos = Math.Max(configuracion.GetValue("Plataforma:Fiscal:MinutosAntesDeLaPrimeraRevision", 1), 0);
        try
        {
            // La primera revisión no corre en el arranque: la base puede estar migrando y un anfitrión de vida corta no deja filas en la bitácora.
            await Task.Delay(TimeSpan.FromMinutes(minutos), detener);
            using var temporizador = new PeriodicTimer(TimeSpan.FromHours(1));
            do
            {
                try
                {
                    await using var alcance = alcances.CreateAsyncScope();
                    if (alcance.ServiceProvider.GetService<IConexionOperacion>() is not null)
                    {
                        var avisos = alcance.ServiceProvider.GetRequiredService<AvisosDeGlobal>();
                        var tareas = alcance.ServiceProvider.GetRequiredService<ITareasProgramadas>();
                        _ = await tareas.EjecutarAsync(AvisosDeGlobal.Tarea, async ct => await avisos.RevisarAsync(ct), detener);
                        var deCola = alcance.ServiceProvider.GetRequiredService<AvisosDeCola>();
                        _ = await tareas.EjecutarAsync(AvisosDeCola.Tarea, async ct => await deCola.RevisarAsync(ct), detener);
                    }
                }
#pragma warning disable CA1031 // Sin base o con la base aún migrando, la revisión no detiene el servidor: se reintenta en la hora siguiente.
                catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    LogRevisionFallida(registro, ex);
                }
            }
            while (await temporizador.WaitForNextTickAsync(detener));
        }
        catch (OperationCanceledException)
        {
            // El servidor se detiene.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo revisar el plazo de la factura global.")]
    private static partial void LogRevisionFallida(ILogger registro, Exception ex);
}
