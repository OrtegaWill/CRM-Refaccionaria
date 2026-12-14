using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// IT-588 (DEC-270): la base de la demostración se reconoce por su marca <c>tipo=demo</c> (<c>core_instalacion_marca</c>, DEC-257/258), no por
/// «DEMO» en los nombres. El generador la fija con el servicio del comando <c>marca-instalacion</c> (excepción R1 a), antes de cualquier dato.
/// </summary>
public static class MarcaDeLaDemo
{
    public static async Task FijarAsync(IServiceProvider servicios, CancellationToken cancelacion)
    {
        await using var alcance = servicios.CreateAsyncScope();
        var resultado = await alcance.ServiceProvider.GetRequiredService<IMarcaDeInstalacion>().FijarAsync(ValoresDeMarca.Demo, null, cancelacion);
        if (!resultado.EsCorrecto)
        {
            throw new InvalidOperationException("No se pudo marcar la base como demostración.");
        }
    }
}
