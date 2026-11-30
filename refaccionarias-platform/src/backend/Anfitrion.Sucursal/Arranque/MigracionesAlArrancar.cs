using Microsoft.Extensions.Options;
using Plataforma.Anfitrion.Sucursal.Configuracion;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;

namespace Plataforma.Anfitrion.Sucursal.Arranque;

/// <summary>
/// Aplica las migraciones de todos los módulos del producto, estén o no cargados, antes de atender peticiones
/// (estrategia-migraciones §2 regla 4, ADR-014 D4). Si una migración ya aplicada cambió, o un guion falla, el servidor
/// no arranca (NFR-MAN-04).
/// </summary>
public sealed class MigracionesAlArrancar(
    IEnumerable<ModuloDelProducto> delProducto,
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
        // Los módulos cargados también son del producto aunque la lista del producto no los nombre.
        var declaraciones = delProducto.Select(m => m.Declaracion)
            .Concat(modulos.Select(m => m.Declaracion))
            .DistinctBy(d => d.Codigo)
            .ToList();
        var aplicadas = await ejecutor.EjecutarAsync(declaraciones, cancellationToken);
        var cantidad = aplicadas.Count;
        registro.LogInformation("Migraciones aplicadas: {Cantidad}", cantidad);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
