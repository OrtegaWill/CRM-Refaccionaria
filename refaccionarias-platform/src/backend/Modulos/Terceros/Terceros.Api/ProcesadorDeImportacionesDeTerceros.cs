using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Terceros.Aplicacion;

namespace Plataforma.Terceros.Api;

/// <summary>
/// Aplica en segundo plano las importaciones de terceros de más de 5 000 filas (SPEC-TER-001 §14.9): una a la vez, en orden, cada una en una sola transacción.
/// Si el servidor se detiene a la mitad, lo que quedó «procesando» se retoma al volver; la importación es repetible sin duplicar.
/// La espera entre revisiones sale de <c>Plataforma:Terceros:SegundosEntreImportaciones</c> (por omisión 5).
/// </summary>
internal sealed partial class ProcesadorDeImportacionesDeTerceros(IServiceScopeFactory alcances, IConfiguration configuracion, ILogger<ProcesadorDeImportacionesDeTerceros> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        var espera = TimeSpan.FromSeconds(Math.Max(configuracion.GetValue("Plataforma:Terceros:SegundosEntreImportaciones", 5), 1));
        var arranque = DateTimeOffset.MinValue;
        try
        {
            using var temporizador = new PeriodicTimer(espera);
            do
            {
                try
                {
                    await using (var alcanceDeCierre = alcances.CreateAsyncScope())
                    {
                        if (arranque == DateTimeOffset.MinValue)
                        {
                            arranque = alcanceDeCierre.ServiceProvider.GetRequiredService<IReloj>().Ahora;
                        }

                        if (await HayPendientesAsync("contenido IS NULL", detener))
                        {
                            _ = await alcanceDeCierre.ServiceProvider.GetRequiredService<ImportarTerceros>().CerrarInterrumpidasAsync(arranque, detener);
                        }
                    }

                    while (await HayPendientesAsync("contenido IS NOT NULL", detener) && !detener.IsCancellationRequested)
                    {
                        await using var alcance = alcances.CreateAsyncScope();
                        if (!await alcance.ServiceProvider.GetRequiredService<ImportarTerceros>().ProcesarSiguienteAsync(detener))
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

    /// <summary>
    /// Revisa con una consulta mínima si hay algo en cola, sin construir el resto de los servicios (el acceso a datos del ORM, por ejemplo): si la base
    /// aún no está lista o no existe la tabla, no hay nada que procesar y no se hace ruido.
    /// </summary>
    private async Task<bool> HayPendientesAsync(string condicion, CancellationToken cancelacion)
    {
        try
        {
            await using var alcance = alcances.CreateAsyncScope();
            return await alcance.ServiceProvider.GetRequiredService<ComandosSql>().ContarAsync("SELECT COUNT(*) FROM ter_importacion WHERE estado = 'procesando' AND " + condicion, cancelacion) > 0;
        }
#pragma warning disable CA1031 // Sin base o sin tabla (el servidor aún migra, o es una prueba sin base) simplemente no hay nada en cola.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "El proceso de importaciones en segundo plano falló en una vuelta.")]
    private static partial void LogVueltaFallida(ILogger registro, Exception ex);
}
