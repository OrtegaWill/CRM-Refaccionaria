using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Aplicacion;

namespace Plataforma.Inventarios.Api;

/// <summary>
/// Las tareas programadas de INV (SPEC-INV-001 §9): liberar las reservas vencidas cada <c>Plataforma:Inventarios:MinutosEntreLiberaciones</c> (por omisión 5) y verificar los saldos cada
/// <c>Plataforma:Inventarios:HorasEntreVerificaciones</c> (por omisión 24) y publicar la existencia a las demás sucursales cada <c>MinutosEntrePublicacionesDeExistencia</c> (por omisión 15, por lotes de <c>ConceptosPorEventoDeExistencia</c>, por omisión 1000; parámetros técnicos, SC-035 D-T04). Cada ejecución queda en <c>core_tarea_ejecucion</c>. Sin base o sin tablas no hace nada ni ruido (L21);
/// <c>Plataforma:Inventarios:TareasProgramadas = false</c> las apaga.
/// </summary>
internal sealed partial class TareasPeriodicasDeInventarios(IServiceScopeFactory alcances, IConfiguration configuracion, ILogger<TareasPeriodicasDeInventarios> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        if (string.Equals(configuracion["Plataforma:Inventarios:TareasProgramadas"], "false", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var minutos = Math.Max(configuracion.GetValue("Plataforma:Inventarios:MinutosEntreLiberaciones", 5), 1);
        var horas = Math.Max(configuracion.GetValue("Plataforma:Inventarios:HorasEntreVerificaciones", 24), 1);
        var proximaVerificacion = DateTimeOffset.UtcNow.AddMinutes(1);
        var minutosDeExistencia = Math.Max(configuracion.GetValue("Plataforma:Inventarios:MinutosEntrePublicacionesDeExistencia", 15), 1);
        var proximaPublicacion = DateTimeOffset.UtcNow.AddMinutes(1);
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(Math.Max(configuracion.GetValue("Plataforma:Inventarios:MinutosAntesDeLaPrimeraVuelta", 1), 0)), detener);
            using var temporizador = new PeriodicTimer(TimeSpan.FromMinutes(minutos));
            do
            {
                var publicar = DateTimeOffset.UtcNow >= proximaPublicacion;
                await UnaVueltaAsync(DateTimeOffset.UtcNow >= proximaVerificacion, publicar, detener);
                if (DateTimeOffset.UtcNow >= proximaVerificacion)
                {
                    proximaVerificacion = DateTimeOffset.UtcNow.AddHours(horas);
                }

                if (publicar)
                {
                    proximaPublicacion = DateTimeOffset.UtcNow.AddMinutes(minutosDeExistencia);
                }
            }
            while (await temporizador.WaitForNextTickAsync(detener));
        }
        catch (OperationCanceledException)
        {
            // El servidor se detiene.
        }
    }

    private async Task UnaVueltaAsync(bool verificar, bool publicar, CancellationToken detener)
    {
#pragma warning disable CA1031 // Un fallo de una vuelta no detiene el proceso: se registra y se reintenta en la siguiente.
        try
        {
            await using var alcance = alcances.CreateAsyncScope();
            var tareas = alcance.ServiceProvider.GetRequiredService<ITareasProgramadas>();
            var inv = alcance.ServiceProvider.GetRequiredService<TareasDeInventarios>();
            _ = await tareas.EjecutarAsync(TareasDeInventarios.TareaDeVencidas, async ct => $"{await inv.LiberarReservasVencidasAsync(ct)} reservas liberadas", detener);
            if (publicar)
            {
                var tope = Math.Max(configuracion.GetValue("Plataforma:Inventarios:ConceptosPorEventoDeExistencia", PublicarExistenciaRed.ConceptosPorEventoPorOmision), 1);
                var existencia = alcance.ServiceProvider.GetRequiredService<PublicarExistenciaRed>();
                _ = await tareas.EjecutarAsync(PublicarExistenciaRed.Tarea, async ct => $"{await existencia.PublicarAsync(tope, ct)} eventos de existencia publicados", detener);
            }

            if (verificar)
            {
                _ = await tareas.EjecutarAsync(
                    TareasDeInventarios.TareaDeVerificacion,
                    async ct =>
                    {
                        var resultados = await inv.VerificarSaldosAsync(ct);
                        var diferencias = resultados.Sum(r => r.Diferencias);
                        if (diferencias > 0)
                        {
                            LogDiferencias(registro, diferencias);
                        }

                        return $"{resultados.Sum(r => r.SaldosRevisados)} saldos revisados, {diferencias} diferencias";
                    },
                    detener);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogVueltaFallida(registro, ex);
        }
#pragma warning restore CA1031
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "La verificación de saldos de inventario encontró {Diferencias} diferencias: revíselas en Existencias y recalcule esos saldos (inv.saldo.recalcular).")]
    private static partial void LogDiferencias(ILogger registro, int diferencias);

    [LoggerMessage(Level = LogLevel.Error, Message = "Las tareas programadas de inventarios fallaron en una vuelta.")]
    private static partial void LogVueltaFallida(ILogger registro, Exception ex);
}
