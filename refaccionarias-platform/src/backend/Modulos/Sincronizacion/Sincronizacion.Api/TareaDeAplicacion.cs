using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Plataforma.Compartido.Datos;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Sincronizacion.Api;

/// <summary>
/// Tarea del central que aplica lo recibido (SPEC-SYN-002 §8.3 punto 1): despierta cada <c>IntervaloSegundos</c> y cuando la recepción guarda un
/// lote; busca las sucursales con eventos por aplicar o en espera y las aplica en paralelo, hasta <c>SucursalesEnParalelo</c>. Que una sucursal la
/// aplique uno solo lo asegura el candado de <see cref="AplicarPendientes"/>. Solo la agrega el central; no construye nada si no hay base (L21).
/// <c>AplicacionAutomatica = false</c> la apaga (pruebas que llaman las vueltas a mano).
/// </summary>
public sealed partial class TareaDeAplicacion(
    IServiceScopeFactory alcances, SenalDeAplicacion senal, IOptions<OpcionesDeAplicacion> opciones, ILogger<TareaDeAplicacion> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!opciones.Value.AplicacionAutomatica)
        {
            return;
        }

        try
        {
            var intervalo = TimeSpan.FromSeconds(Math.Max(opciones.Value.IntervaloSegundos, 1));
            while (!stoppingToken.IsCancellationRequested)
            {
                _ = await senal.EsperarAsync(intervalo, stoppingToken);
                try
                {
                    await VueltaAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    LogVueltaFallida(registro, ex);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // El central se detiene.
        }
    }

    private async Task VueltaAsync(CancellationToken detener)
    {
        IReadOnlyList<Guid> sucursales;
        await using (var alcance = alcances.CreateAsyncScope())
        {
            sucursales = await new ComandosSql(alcance.ServiceProvider.GetRequiredService<IConexionOperacion>()).ListarAsync(
                "SELECT DISTINCT sucursal_id FROM syn_bandeja_entrada WHERE estado IN (@recibido, @espera)",
                l => l.GetGuid(0), detener, ("@recibido", ReglasDeAplicacion.Recibido), ("@espera", ReglasDeAplicacion.EnEspera));
        }

        await Parallel.ForEachAsync(
            sucursales,
            new ParallelOptions { MaxDegreeOfParallelism = Math.Max(opciones.Value.SucursalesEnParalelo, 1), CancellationToken = detener },
            async (sucursal, ct) =>
            {
                try
                {
                    await using var alcance = alcances.CreateAsyncScope();
                    _ = await alcance.ServiceProvider.GetRequiredService<AplicarPendientes>().EjecutarAsync(sucursal, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Una sucursal que falla no detiene a las demás.
                    LogSucursalFallida(registro, ex);
                }
            });
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Una vuelta de la aplicación en el central falló; se reintenta en la siguiente.")]
    private static partial void LogVueltaFallida(ILogger registro, Exception ex);

    [LoggerMessage(Level = LogLevel.Warning, Message = "La aplicación de una sucursal falló; se reintenta en la siguiente vuelta.")]
    private static partial void LogSucursalFallida(ILogger registro, Exception ex);
}
