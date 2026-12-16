using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Plataforma.Compartido.Configuracion;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Sincronizacion.Api;

/// <summary>
/// Tarea de la sucursal que publica los rechazos de PC de cada hora cerrada como <c>syn.pc.rechazada</c> v1 (IT-695; <see cref="PublicarRechazosDePc"/>).
/// Despierta cada <see cref="Intervalo"/> (valor técnico, no de negocio); la primera vuelta, también tras ese intervalo. Se apaga con
/// <c>Enlace:EnvioAutomatico = false</c>, como el envío, y no construye nada si no hay base configurada (L21). Una vuelta fallida se registra y se
/// reintenta en la siguiente: la marca y los eventos van en una transacción, así que nada se publica dos veces.
/// </summary>
internal sealed partial class TareaDeRechazosDePc(
    IServiceScopeFactory alcances, IConfiguration configuracion, IOptions<OpcionesDelEnlace> opciones, ILogger<TareaDeRechazosDePc> registro) : BackgroundService
{
    public static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        if (!opciones.Value.EnvioAutomatico || string.IsNullOrWhiteSpace(configuracion[ClavesConfiguracion.CadenaConexion]))
        {
            return;
        }

        try
        {
            using var temporizador = new PeriodicTimer(Intervalo);
            while (await temporizador.WaitForNextTickAsync(detener))
            {
                try
                {
                    await using var alcance = alcances.CreateAsyncScope();
                    _ = await alcance.ServiceProvider.GetRequiredService<PublicarRechazosDePc>().EjecutarAsync(detener);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Una vuelta de la publicación de rechazos de PC falló; se reintenta en la siguiente.")]
    private static partial void LogVueltaFallida(ILogger registro, Exception ex);
}
