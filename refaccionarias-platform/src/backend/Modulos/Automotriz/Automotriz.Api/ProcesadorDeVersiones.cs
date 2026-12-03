using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Plataforma.Automotriz.Aplicacion;

namespace Plataforma.Automotriz.Api;

/// <summary>
/// Aplica en segundo plano los paquetes de más de 5,000 filas (DEC-116 punto 10): uno a la vez, por lotes. Si el servidor se detiene a la mitad, la versión que quedó
/// «cargando» se retoma al volver en el lote que sigue. La espera entre revisiones sale de <c>Automotriz:Paquete:SegundosEntreRevisiones</c> (por omisión 5).
/// </summary>
internal sealed partial class ProcesadorDeVersiones(IServiceScopeFactory alcances, IConfiguration configuracion, ILogger<ProcesadorDeVersiones> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        var espera = TimeSpan.FromSeconds(Math.Max(configuracion.GetValue("Automotriz:Paquete:SegundosEntreRevisiones", 5), 1));
        try
        {
            using var temporizador = new PeriodicTimer(espera);
            do
            {
                try
                {
                    while (!detener.IsCancellationRequested && await HayPendientesAsync(detener))
                    {
                        await using var alcance = alcances.CreateAsyncScope();
                        if (!await alcance.ServiceProvider.GetRequiredService<CargaEnSegundoPlano>().ProcesarSiguienteAsync(detener))
                        {
                            break;
                        }
                    }
                }
#pragma warning disable CA1031 // Un fallo de una vuelta no detiene el proceso: se registra y se reintenta en la siguiente.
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

    /// <summary>Consulta mínima: si la base aún no está lista o no existe la tabla, no hay nada que procesar y no se hace ruido.</summary>
    private async Task<bool> HayPendientesAsync(CancellationToken cancelacion)
    {
        try
        {
            await using var alcance = alcances.CreateAsyncScope();
            return await alcance.ServiceProvider.GetRequiredService<CargaEnSegundoPlano>().HayPendientesAsync(cancelacion);
        }
#pragma warning disable CA1031 // Sin base o sin tabla (el servidor aún migra) simplemente no hay nada en cola.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "El proceso de carga de versiones del catálogo automotriz falló en una vuelta.")]
    private static partial void LogVueltaFallida(ILogger registro, Exception ex);
}
