using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Aplicacion;

namespace Plataforma.Finanzas.Api;

/// <summary>
/// Las tareas programadas de FIN (SPEC-FIN-001 §5.1): avisar los clientes con documentos vencidos y verificar los saldos, cada <c>Plataforma:Finanzas:HorasEntreVerificaciones</c> (por omisión 24).
/// Cada ejecución queda en <c>core_tarea_ejecucion</c>. Sin base o sin tablas no hace nada ni ruido (L21); <c>Plataforma:Finanzas:TareasProgramadas = false</c> las apaga.
/// </summary>
internal sealed partial class TareasPeriodicasDeFinanzas(IServiceScopeFactory alcances, IConfiguration configuracion, ILogger<TareasPeriodicasDeFinanzas> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        if (string.Equals(configuracion["Plataforma:Finanzas:TareasProgramadas"], "false", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var horas = Math.Max(configuracion.GetValue("Plataforma:Finanzas:HorasEntreVerificaciones", 24), 1);
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(Math.Max(configuracion.GetValue("Plataforma:Finanzas:MinutosAntesDeLaPrimeraVuelta", 2), 0)), detener);
            using var temporizador = new PeriodicTimer(TimeSpan.FromHours(horas));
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
            var fin = alcance.ServiceProvider.GetRequiredService<TareasDeFinanzas>();
            var aviso = await fin.EjecutarAvisoDeVencidosAsync(tareas, detener);
            foreach (var fallo in aviso?.Fallos ?? [])
            {
                LogAvisoFallido(registro, fallo.TerceroId, fallo.Error);
            }

            _ = await tareas.EjecutarAsync(
                TareasDeFinanzas.TareaDeVerificacion,
                async ct =>
                {
                    var resultados = await fin.VerificarSaldosAsync(ct);
                    var diferencias = resultados.Sum(r => r.Diferencias);
                    if (diferencias > 0)
                    {
                        LogDiferencias(registro, diferencias);
                    }

                    return $"{resultados.Sum(r => r.SaldosRevisados)} saldos revisados, {diferencias} diferencias";
                },
                detener);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogVueltaFallida(registro, ex);
        }
#pragma warning restore CA1031
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "La verificación de saldos de finanzas encontró {Diferencias} diferencias: un administrador debe revisar el libro de esos documentos.")]
    private static partial void LogDiferencias(ILogger registro, int diferencias);

    [LoggerMessage(Level = LogLevel.Error, Message = "El aviso de vencidos falló para el cliente {TerceroId}; se reintenta en la siguiente vuelta.")]
    private static partial void LogAvisoFallido(ILogger registro, Guid terceroId, Exception ex);

    [LoggerMessage(Level = LogLevel.Error, Message = "Las tareas programadas de finanzas fallaron en una vuelta.")]
    private static partial void LogVueltaFallida(ILogger registro, Exception ex);
}
