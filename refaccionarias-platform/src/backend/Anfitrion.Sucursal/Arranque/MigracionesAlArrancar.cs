using Microsoft.Extensions.Options;
using Plataforma.Anfitrion.Sucursal.Configuracion;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;

namespace Plataforma.Anfitrion.Sucursal.Arranque;

/// <summary>
/// Aplica las migraciones de todos los módulos cargados antes de atender peticiones. Si una migración ya aplicada
/// cambió, o un guion falla, el servidor no arranca (NFR-MAN-04).
/// </summary>
public sealed class MigracionesAlArrancar(
    IEnumerable<IModulo> modulos,
    IOptions<OpcionesPlataforma> opciones,
    IReloj reloj,
    ILogger<MigracionesAlArrancar> registro) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var configuracion = opciones.Value;
        if (!configuracion.Migraciones.EjecutarAlArrancar)
        {
            registro.LogWarning("Las migraciones al arrancar están desactivadas por configuración.");
            return;
        }

        if (string.IsNullOrWhiteSpace(configuracion.BaseDatos.CadenaConexion) || string.IsNullOrWhiteSpace(configuracion.Migraciones.Ruta))
        {
            throw new ArranqueInvalidoException(
                ["Falta Plataforma:BaseDatos:CadenaConexion o Plataforma:Migraciones:Ruta (variables Plataforma__BaseDatos__CadenaConexion y Plataforma__Migraciones__Ruta)."]);
        }

        var ejecutor = new EjecutorMigraciones(configuracion.BaseDatos.CadenaConexion, configuracion.Migraciones.Ruta, reloj);
        var declaraciones = modulos.Select(m => m.Declaracion).ToList();
        var aplicadas = await ejecutor.EjecutarAsync(declaraciones, cancellationToken);
        var cantidad = aplicadas.Count;
        registro.LogInformation("Migraciones aplicadas: {Cantidad}", cantidad);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
