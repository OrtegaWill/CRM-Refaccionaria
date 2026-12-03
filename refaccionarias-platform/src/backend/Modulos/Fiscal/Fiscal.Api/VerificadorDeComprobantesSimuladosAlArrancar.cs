using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Datos;
using Plataforma.Fiscal.Aplicacion.Proveedores;

namespace Plataforma.Fiscal.Api;

/// <summary>
/// Candado 3 del simulador (SPEC-FIS-001 §6.1 punto 8): fuera de <c>Development</c> y <c>Pruebas</c>, un comprobante con <c>ambiente = 'simulado'</c> en la base impide arrancar.
/// Corre después de las migraciones (el anfitrión registra antes su servicio). En desarrollo y pruebas no toca la base; sin cadena de conexión no hace nada (L21). Si no puede
/// leer la base, el arranque falla: el candado cierra y no abre.
/// </summary>
internal sealed class VerificadorDeComprobantesSimuladosAlArrancar(IServiceScopeFactory alcances, IConfiguration configuracion, IHostEnvironment entorno) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (VerificacionDeProveedores.EsEntornoDeDesarrollo(entorno.EnvironmentName) || string.IsNullOrWhiteSpace(configuracion[ClavesConfiguracion.CadenaConexion]))
        {
            return;
        }

        await using var alcance = alcances.CreateAsyncScope();
        var problemas = await VerificacionDeComprobantesSimulados.ProblemasAsync(
            alcance.ServiceProvider.GetRequiredService<ComandosSql>(), entorno.EnvironmentName, cancellationToken);
        if (problemas.Count > 0)
        {
            throw new ArranqueFiscalInvalidoException(problemas);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
