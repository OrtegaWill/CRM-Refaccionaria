using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Plataforma.Compartido.Datos;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.NotasDeCredito;

namespace Plataforma.Fiscal.Api;

/// <summary>
/// La cola de timbrado en segundo plano (SPEC-FIS-001 §6.1 punto 8), con el patrón de <c>ProcesadorDeImportaciones</c>: cada 5 segundos atiende las entradas listas, una por alcance, hasta que no
/// queda nada o una pide detenerse. <c>Plataforma:Fiscal:TareasProgramadas = false</c> lo apaga. Sin base configurada no hace nada (L21).
/// </summary>
internal sealed partial class ProcesadorDeLaColaFiscal(
    IServiceScopeFactory alcances, IConfiguration configuracion, ArranqueDeLaCola arranque, SenalDeTimbrado senal, ILogger<ProcesadorDeLaColaFiscal> registro) : BackgroundService
{
    public const string ClaveEncendido = "Plataforma:Fiscal:TareasProgramadas";

    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        if (!configuracion.GetValue(ClaveEncendido, true))
        {
            return;
        }

        // El arranque queda fijado al construir este servicio: lo pendiente de antes se busca por referencia antes de enviarse (punto 8).
        LogArranque(registro, arranque.Instante);
        try
        {
            using var temporizador = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(configuracion.GetValue("Plataforma:Fiscal:SegundosEntreVueltas", 5), 1)));
            do
            {
                try
                {
                    var vuelta = VueltaDeCola.Siguiente;
                    while (vuelta == VueltaDeCola.Siguiente && !detener.IsCancellationRequested)
                    {
                        await using var alcance = alcances.CreateAsyncScope();
                        if (alcance.ServiceProvider.GetService<IConexionOperacion>() is null)
                        {
                            break;
                        }

                        vuelta = await alcance.ServiceProvider.GetRequiredService<ProcesadorDeCola>().ProcesarSiguienteAsync(detener);
                        if (vuelta == VueltaDeCola.Siguiente)
                        {
                            // Se atendió una entrada (quizá un timbrado): la nota de crédito no espera al siguiente minuto (punto 13).
                            senal.Avisar();
                        }
                    }
                }
#pragma warning disable CA1031 // Un fallo de una vuelta (sin base, la base aún migra) no detiene el proceso: se registra y se reintenta en la siguiente.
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

    [LoggerMessage(Level = LogLevel.Information, Message = "La cola fiscal arrancó en {Instante}; lo pendiente de antes se busca por referencia antes de enviarse.")]
    private static partial void LogArranque(ILogger registro, DateTimeOffset instante);

    [LoggerMessage(Level = LogLevel.Warning, Message = "La cola fiscal falló en una vuelta.")]
    private static partial void LogVueltaFallida(ILogger registro, Exception ex);
}
