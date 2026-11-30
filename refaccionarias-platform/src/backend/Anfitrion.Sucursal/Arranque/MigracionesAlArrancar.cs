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
    IHostEnvironment entorno,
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

        // Una ruta relativa se resuelve respecto de la raíz de contenido del anfitrión (con "dotnet run", la carpeta
        // Anfitrion.Sucursal), no del directorio de trabajo del proceso, que cambia según quién lo lance.
        var raiz = Path.GetFullPath(configuracion.Migraciones.Ruta, entorno.ContentRootPath);
        if (!Directory.Exists(raiz))
        {
            throw new ArranqueInvalidoException(
                [$"La carpeta de migraciones '{raiz}' no existe. Revise Plataforma:Migraciones:Ruta (una ruta relativa se toma desde la raíz de contenido '{entorno.ContentRootPath}')."]);
        }

        var ejecutor = new EjecutorMigraciones(configuracion.BaseDatos.CadenaConexion, raiz, reloj);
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
