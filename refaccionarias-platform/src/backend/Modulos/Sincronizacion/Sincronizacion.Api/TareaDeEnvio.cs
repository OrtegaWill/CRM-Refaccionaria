using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Sincronizacion.Api;

/// <summary>
/// Tarea del servidor de la sucursal que envía la bandeja y el latido al central (SPEC-SYN-002 §8.1): despierta cada
/// <c>syn.envio.intervalo_segundos</c> y cuando la bandeja confirma eventos nuevos. Sin enlace no hace nada (y en el central no hay enlace de
/// sucursal). Que corra una sola a la vez por servidor lo asegura el candado de <see cref="EnviarAlCentral"/>. No construye nada si no hay base
/// configurada (L21). <c>EnvioAutomatico = false</c> la apaga (pruebas que llaman las vueltas a mano).
/// </summary>
internal sealed partial class TareaDeEnvio(IServiceScopeFactory alcances, SenalDeEnvio senal, IOptions<OpcionesDelEnlace> opciones, ILogger<TareaDeEnvio> registro)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        if (!opciones.Value.EnvioAutomatico)
        {
            return;
        }

        try
        {
            var intervalo = TimeSpan.FromSeconds(Math.Max(opciones.Value.IntervaloSegundos, 1));
            var ultimoLatido = DateTimeOffset.MinValue;
            while (!detener.IsCancellationRequested)
            {
                _ = await senal.EsperarAsync(intervalo, detener);
                try
                {
                    await using var alcance = alcances.CreateAsyncScope();
                    if (DateTimeOffset.UtcNow - ultimoLatido >= intervalo)
                    {
                        ultimoLatido = DateTimeOffset.UtcNow;
                        var latido = await alcance.ServiceProvider.GetRequiredService<EnviarLatido>().EjecutarAsync(detener);

                        // Versiones (SYN-05, IT-503): tras un latido correcto se baja y activa lo que anunció el central.
                        if (latido == VueltaDelEnlace.Enviada && alcance.ServiceProvider.GetRequiredService<IOptions<OpcionesDeVersiones>>().Value.DescargaAutomatica)
                        {
                            _ = await alcance.ServiceProvider.GetRequiredService<BajarVersiones>().EjecutarAsync(detener);
                        }

                        // Cambios y órdenes (SYN-06, IT-584): tras un latido correcto se ejecutan las órdenes recibidas y se bajan los cambios.
                        if (latido == VueltaDelEnlace.Enviada && alcance.ServiceProvider.GetRequiredService<IOptions<OpcionesDeCambiosYOrdenes>>().Value.Automatico)
                        {
                            _ = await alcance.ServiceProvider.GetRequiredService<EjecutarOrdenesDelCentral>().EjecutarAsync(detener);
                            _ = await alcance.ServiceProvider.GetRequiredService<BajarCambios>().EjecutarAsync(detener);
                        }

                        // PCs al central (IT-647): una sola vez por enlace, tras un latido correcto y antes de enviar, para que viajen en este envío.
                        if (latido == VueltaDelEnlace.Enviada)
                        {
                            _ = await alcance.ServiceProvider.GetRequiredService<ReenviarPcs>().EjecutarAsync(detener);
                        }
                    }

                    _ = await alcance.ServiceProvider.GetRequiredService<EnviarAlCentral>().EjecutarAsync(detener);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    LogVueltaFallida(registro, ex);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // El servidor se detiene.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Una vuelta del envío al central falló; se reintenta en la siguiente.")]
    private static partial void LogVueltaFallida(ILogger registro, Exception ex);
}
