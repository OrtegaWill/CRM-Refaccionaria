using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Sincronizacion.Infraestructura;

/// <summary>
/// Implementa el puerto de CORE que identifica la PC de una petición (ADR-016): el valor de <c>X-Dispositivo</c> es el identificador de
/// la PC, que no es secreto, así que <see cref="BastaParaAbrirSesion"/> es falso: abrir o renovar sesión exige la prueba de posesión.
/// Es un servicio de un solo ejemplar porque el arranque lo consulta fuera de una petición; cada consulta abre su propio alcance.
/// </summary>
internal sealed class VerificadorDeDispositivo(IServiceScopeFactory alcances) : IVerificadorDispositivo
{
    public bool EsDeDesarrollo => false;

    public bool BastaParaAbrirSesion => false;

    public async Task<DispositivoVerificado?> VerificarAsync(string? token, CancellationToken cancelacion)
    {
        await using var alcance = alcances.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<IdentificarDispositivo>().EjecutarAsync(token, cancelacion);
    }
}
