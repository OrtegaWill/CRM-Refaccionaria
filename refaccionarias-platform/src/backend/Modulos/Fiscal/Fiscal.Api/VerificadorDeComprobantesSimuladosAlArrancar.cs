using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Datos;
using Plataforma.Fiscal.Aplicacion.Proveedores;

namespace Plataforma.Fiscal.Api;

/// <summary>
/// Candado 3 del simulador (SPEC-FIS-001 §6.1 punto 8): fuera de <c>Development</c> y <c>Pruebas</c>, un comprobante con <c>ambiente = 'simulado'</c> en la base impide arrancar.
/// Corre después de las migraciones (el anfitrión registra antes su servicio). En desarrollo y pruebas no toca la base; sin cadena de conexión no hace nada (L21). Si lee la base
/// y falla (sin la tabla, sin permiso), el arranque falla: el candado cierra y no abre. La única excepción es no llegar al servidor de MySQL: con la verificación real del
/// esquema, que corre antes contra la misma base, ese arranque ya se detuvo; solo llega aquí cuando las pruebas de arranque sin base sustituyen esa verificación (AC-IT005-9).
/// </summary>
internal sealed partial class VerificadorDeComprobantesSimuladosAlArrancar(
    IServiceScopeFactory alcances, IConfiguration configuracion, IHostEnvironment entorno, ILogger<VerificadorDeComprobantesSimuladosAlArrancar> registro) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (VerificacionDeProveedores.EsEntornoDeDesarrollo(entorno.EnvironmentName) || string.IsNullOrWhiteSpace(configuracion[ClavesConfiguracion.CadenaConexion]))
        {
            return;
        }

        await using var alcance = alcances.CreateAsyncScope();
        IReadOnlyList<string> problemas;
        try
        {
            problemas = await VerificacionDeComprobantesSimulados.ProblemasAsync(
                alcance.ServiceProvider.GetRequiredService<ComandosSql>(), entorno.EnvironmentName, cancellationToken);
        }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.UnableToConnectToHost)
        {
            SinServidor(registro, ex);
            return;
        }

        if (problemas.Count > 0)
        {
            throw new ArranqueFiscalInvalidoException(problemas);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Candado 3 del simulador sin revisar: no se llegó al servidor de MySQL (la verificación del esquema decide el arranque).")]
    private static partial void SinServidor(ILogger registro, Exception ex);
}
