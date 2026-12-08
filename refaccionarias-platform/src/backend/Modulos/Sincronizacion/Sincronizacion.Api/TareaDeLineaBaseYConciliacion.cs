using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Sincronizacion.Api;

/// <summary>
/// Tarea del servidor de la sucursal (SPEC-SYN-002 §8.6 y §8.10): cada intervalo, (1) con <c>LineaBaseAutomatica</c>, sube la línea base preparada y,
/// si no hay y el enlace es «adoptar» sin envíos, la toma; (2) con <c>ConciliacionAutomatica</c>, a partir de <c>HoraDeConciliacion</c> hora local,
/// concilia el día local cerrado y repite lo marcado. La línea base automática viene apagada: la dispara el alta (SYN-05, portal). Sin enlace
/// no hace nada y en el central no existe (no hay enlace de sucursal). Una vuelta fallida se registra y se reintenta en la siguiente.
/// </summary>
internal sealed partial class TareaDeLineaBaseYConciliacion(IServiceScopeFactory alcances, IOptions<OpcionesDeLineaBase> opciones, ILogger<TareaDeLineaBaseYConciliacion> registro)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        var o = opciones.Value;
        if (!o.LineaBaseAutomatica && !o.ConciliacionAutomatica)
        {
            return;
        }

        try
        {
            var intervalo = TimeSpan.FromSeconds(Math.Max(o.IntervaloDeConciliacionSegundos, 1));
            using var reloj = new PeriodicTimer(intervalo);
            while (await reloj.WaitForNextTickAsync(detener))
            {
                try
                {
                    await using var alcance = alcances.CreateAsyncScope();
                    var servicios = alcance.ServiceProvider;
                    if (o.LineaBaseAutomatica)
                    {
                        var subida = await servicios.GetRequiredService<SubirLineaBase>().EjecutarAsync(detener);
                        if (subida.Vuelta == VueltaDeLineaBase.SinLineaBase)
                        {
                            _ = await servicios.GetRequiredService<TomarLineaBase>().EjecutarAsync(detener);
                        }
                    }

                    if (o.ConciliacionAutomatica && HoraCumplida(o, DateTimeOffset.UtcNow))
                    {
                        _ = await servicios.GetRequiredService<ConciliarDelDia>().EjecutarDelDiaCerradoAsync(detener);
                    }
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

    /// <summary>Ya pasó la hora de conciliar (hora local de la zona del servidor; la fecha del día cerrado la da la zona de la sucursal en el caso de uso).</summary>
    private static bool HoraCumplida(OpcionesDeLineaBase o, DateTimeOffset ahora) =>
        !TimeOnly.TryParseExact(o.HoraDeConciliacion, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var hora) || TimeOnly.FromDateTime(ahora.LocalDateTime) >= hora;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Una vuelta de la línea base o la conciliación falló; se reintenta en la siguiente.")]
    private static partial void LogVueltaFallida(ILogger registro, Exception ex);
}
