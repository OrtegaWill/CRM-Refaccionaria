using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using Plataforma.Compartido.Configuracion;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Migraciones;
using Plataforma.Fiscal.Aplicacion.Proveedores;

namespace Plataforma.Fiscal.Api;

/// <summary>
/// Candado 3 del simulador (SPEC-FIS-001 §6.1 punto 8): fuera de <c>Development</c> y <c>Pruebas</c>, un comprobante con <c>ambiente = 'simulado'</c> en la base impide arrancar.
/// Corre después de las migraciones (el anfitrión registra antes su servicio). En desarrollo y pruebas no toca la base; sin cadena de conexión no hace nada (L21). Falla cerrado:
/// si no puede comprobar (sin servidor, sin la tabla, sin permiso), el servidor no arranca.
/// </summary>
internal sealed class VerificadorDeComprobantesSimuladosAlArrancar(
    IVerificadorDeComprobantesSimulados verificador, IConfiguration configuracion, IHostEnvironment entorno) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) =>
        VerificacionDeProveedores.EsEntornoDeDesarrollo(entorno.EnvironmentName) || string.IsNullOrWhiteSpace(configuracion[ClavesConfiguracion.CadenaConexion])
            ? Task.CompletedTask
            : verificador.VerificarAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// La comprobación del candado 3 contra la base; lanza <see cref="ArranqueFiscalInvalidoException"/> si hay simulados o si no puede comprobar. Es un puerto, como el de la
/// verificación del esquema, para que las pruebas de arranque que no usan base puedan sustituirlo.
/// </summary>
public interface IVerificadorDeComprobantesSimulados
{
    Task VerificarAsync(CancellationToken cancelacion);
}

/// <summary>
/// La comprobación real. Mientras la base no responda reintenta de forma acotada, con los mismos ajustes que la verificación del esquema (DEC-063).
/// </summary>
public sealed class VerificadorDeComprobantesSimulados(IServiceScopeFactory alcances, IConfiguration configuracion, IHostEnvironment entorno) : IVerificadorDeComprobantesSimulados
{
    public async Task VerificarAsync(CancellationToken cancelacion)
    {
        var intentos = Math.Max(1, configuracion.GetValue("Plataforma:Migraciones:ReintentosDeConexion", ReintentosDeConexion.IntentosPorOmision));
        var espera = TimeSpan.FromSeconds(Math.Max(0, configuracion.GetValue(
            "Plataforma:Migraciones:EsperaEntreReintentosSegundos", (int)ReintentosDeConexion.EsperaPorOmision.TotalSeconds)));
        IReadOnlyList<string> problemas;
        for (var intento = 1; ; intento++)
        {
            try
            {
                await using var alcance = alcances.CreateAsyncScope();
                problemas = await VerificacionDeComprobantesSimulados.ProblemasAsync(
                    alcance.ServiceProvider.GetRequiredService<ComandosSql>(), entorno.EnvironmentName, cancelacion);
                break;
            }
            catch (MySqlException ex) when (ex.IsTransient && intento < intentos)
            {
                await Task.Delay(espera, cancelacion);
            }
            catch (MySqlException ex)
            {
                throw new ArranqueFiscalInvalidoException(
                    [$"No se pudo comprobar que la base no tenga comprobantes simulados, tras {intento} intento(s): {ex.Message} (SPEC-FIS-001 §6.1 punto 8, candado 3)."]);
            }
        }

        if (problemas.Count > 0)
        {
            throw new ArranqueFiscalInvalidoException(problemas);
        }
    }
}
