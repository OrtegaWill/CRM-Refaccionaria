using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.NotasDeCredito;

namespace Plataforma.Fiscal.Api;

/// <summary>
/// La nota de crédito por devolución (SPEC-FIS-001 §6.1 punto 13): cada minuto y cuando la cola avisa que atendió algo, crea los egresos que falten; una vez al día deja en la bitácora de tareas
/// las diferencias entre lo devuelto y los egresos. La primera vuelta espera <c>Plataforma:Fiscal:MinutosAntesDeLaPrimeraRevision</c>: nada se escribe al arrancar (DEC-121).
/// <c>Plataforma:Fiscal:TareasProgramadas = false</c> la apaga. Sin base configurada no hace nada (L21).
/// </summary>
internal sealed partial class EmisorDeNotasDeCredito(
    IServiceScopeFactory alcances, IConfiguration configuracion, SenalDeTimbrado senal, ILogger<EmisorDeNotasDeCredito> registro) : BackgroundService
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
            await Task.Delay(TimeSpan.FromMinutes(minutos), detener);
            var revisada = DateTimeOffset.MinValue;
            while (!detener.IsCancellationRequested)
            {
                try
                {
                    await using var alcance = alcances.CreateAsyncScope();
                    if (alcance.ServiceProvider.GetService<IConexionOperacion>() is not null)
                    {
                        var emision = alcance.ServiceProvider.GetRequiredService<EmisionDeNotasDeCredito>();
                        var ahora = alcance.ServiceProvider.GetRequiredService<IReloj>().Ahora;
                        var completa = ahora - revisada >= TimeSpan.FromDays(1);
                        _ = await emision.EmitirPendientesAsync(completa, detener);
                        if (completa)
                        {
                            revisada = ahora;
                            var tareas = alcance.ServiceProvider.GetRequiredService<ITareasProgramadas>();
                            _ = await tareas.EjecutarAsync(EmisionDeNotasDeCredito.TareaDeRevision, async ct => await emision.RevisarDiferenciasAsync(ct), detener);
                        }
                    }
                }
#pragma warning disable CA1031 // Sin base o con la base aún migrando, la vuelta no detiene el servidor: se reintenta en la siguiente.
                catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    LogVueltaFallida(registro, ex);
                }

                _ = await senal.EsperarAsync(TimeSpan.FromMinutes(1), detener);
            }
        }
        catch (OperationCanceledException)
        {
            // El servidor se detiene.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudieron emitir las notas de crédito pendientes.")]
    private static partial void LogVueltaFallida(ILogger registro, Exception ex);
}
