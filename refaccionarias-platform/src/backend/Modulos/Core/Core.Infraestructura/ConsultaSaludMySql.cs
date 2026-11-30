using Microsoft.Extensions.Logging;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Infraestructura;

/// <summary>Comprueba la conexión a MySQL. El motivo de un fallo va al registro técnico, no a la respuesta.</summary>
public sealed class ConsultaSaludMySql(CoreContexto contexto, ILogger<ConsultaSaludMySql> registro) : IConsultaSalud
{
    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(3);

    public async Task<EstadoSalud> ConsultarAsync(CancellationToken cancelacion)
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelacion);
        limite.CancelAfter(Espera);
        try
        {
            var disponible = await contexto.Database.CanConnectAsync(limite.Token);
            return EstadoSalud.Compuesto(disponible);
        }
        catch (Exception excepcion) when (excepcion is not OperationCanceledException || !cancelacion.IsCancellationRequested)
        {
            registro.LogWarning(excepcion, "La base de datos no respondió a la consulta de salud.");
            return EstadoSalud.Compuesto(false);
        }
    }
}
