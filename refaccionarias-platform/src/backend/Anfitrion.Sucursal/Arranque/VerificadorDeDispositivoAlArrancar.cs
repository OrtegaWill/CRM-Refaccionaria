using Plataforma.Core.Contratos;

namespace Plataforma.Anfitrion.Sucursal.Arranque;

/// <summary>
/// Segunda verificación del arranque (IT-005 P1, ADR-010). Fuera de los entornos de desarrollo y pruebas, el servidor no
/// arranca si alguna implementación registrada de <see cref="IVerificadorDispositivo"/> se declara de desarrollo, ni si no hay
/// ninguna: sin verificador de terminal nadie podría abrir sesión, y con el de desarrollo cualquiera con el token fijo podría.
/// Un entorno que no se reconoce como de desarrollo se trata como producción, así que el error siempre cierra y no abre.
/// </summary>
public sealed class VerificadorDeDispositivoAlArrancar(IEnumerable<IVerificadorDispositivo> verificadores, IHostEnvironment entorno)
    : IHostedService
{
    /// <summary>Nombre del entorno de las pruebas de integración.</summary>
    public const string EntornoDePruebas = "Pruebas";

    public static bool EsEntornoDeDesarrollo(IHostEnvironment entorno)
    {
        ArgumentNullException.ThrowIfNull(entorno);
        return entorno.IsDevelopment() || entorno.IsEnvironment(EntornoDePruebas);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (EsEntornoDeDesarrollo(entorno))
        {
            return Task.CompletedTask;
        }

        var registrados = verificadores.ToList();
        var problemas = new List<string>();
        if (registrados.Count == 0)
        {
            problemas.Add("No hay ninguna implementación de IVerificadorDispositivo: sin ella no se puede abrir sesión (ADR-010).");
        }

        problemas.AddRange(registrados
            .Where(v => v.EsDeDesarrollo)
            .Select(v => $"La implementación {v.GetType().Name} de IVerificadorDispositivo es solo de desarrollo y no puede usarse en el entorno '{entorno.EnvironmentName}' (IT-005 P1)."));

        if (problemas.Count > 0)
        {
            throw new ArranqueInvalidoException(problemas);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
