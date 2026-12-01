using Microsoft.Extensions.Options;
using Plataforma.Anfitrion.Sucursal.Configuracion;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;

namespace Plataforma.Anfitrion.Sucursal.Arranque;

/// <summary>
/// Aplica las migraciones de todos los módulos del producto, estén o no cargados, antes de atender peticiones
/// (estrategia-migraciones §2 regla 4, ADR-014 D4). Si una migración ya aplicada cambió, o un guion falla, el servidor
/// no arranca (NFR-MAN-04). Con <c>EjecutarAlArrancar = false</c> hace lo que dice ADR-014 D5: en desarrollo y pruebas no toca la
/// base y en producción solo verifica que todas las migraciones estén aplicadas, y no arranca si falta alguna. Al conectar con
/// la base reintenta de forma acotada (DEC-063).
/// </summary>
public sealed class MigracionesAlArrancar(
    IEnumerable<ModuloDelProducto> delProducto,
    IEnumerable<IModulo> modulos,
    IOptions<OpcionesPlataforma> opciones,
    IReloj reloj,
    IHostEnvironment entorno,
    IVerificadorDeEsquema verificador,
    IServiceProvider servicios,
    ILogger<MigracionesAlArrancar> registro) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var configuracion = opciones.Value;
        var soloVerificar = !configuracion.Migraciones.EjecutarAlArrancar;
        if (soloVerificar && VerificadorDeDispositivoAlArrancar.EsEntornoDeDesarrollo(entorno))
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

        var reintentos = new ReintentosDeConexion(
            configuracion.Migraciones.ReintentosDeConexion, TimeSpan.FromSeconds(Math.Max(0, configuracion.Migraciones.EsperaEntreReintentosSegundos)));
        var ejecutor = new EjecutorMigraciones(configuracion.BaseDatos.CadenaConexion, raiz, reloj, reintentos);
        // Los módulos cargados también son del producto aunque la lista del producto no los nombre.
        var declaraciones = delProducto.Select(m => m.Declaracion)
            .Concat(modulos.Select(m => m.Declaracion))
            .DistinctBy(d => d.Codigo)
            .ToList();
        if (soloVerificar)
        {
            await verificador.VerificarAsync(ejecutor, declaraciones, cancellationToken);
            registro.LogInformation("Migraciones verificadas: todas están aplicadas.");
            await RegistrarPermisosAsync(declaraciones, cancellationToken);
            return;
        }

        var aplicadas = await ejecutor.EjecutarAsync(declaraciones, cancellationToken);
        var cantidad = aplicadas.Count;
        registro.LogInformation("Migraciones aplicadas: {Cantidad}", cantidad);
        await RegistrarPermisosAsync(declaraciones, cancellationToken);
    }

    /// <summary>
    /// Da de alta o actualiza en <c>core_permiso</c> los permisos que declara cada módulo (hueco 5 de SC-010). Nunca borra. Sin la tabla
    /// de permisos (una base sin las migraciones de CORE, como la de algunas pruebas de arranque) no hay nada que registrar.
    /// </summary>
    private async Task RegistrarPermisosAsync(IReadOnlyList<ModuloDeclaracion> declaraciones, CancellationToken cancelacion)
    {
        await using var alcance = servicios.CreateAsyncScope();
        if (alcance.ServiceProvider.GetService<IRegistroDePermisos>() is not { } permisos)
        {
            return;
        }

        try
        {
            var (alta, concesiones) = await permisos.RegistrarAsync(declaraciones, cancelacion);
            registro.LogInformation("Permisos de módulos registrados: {Permisos} nuevos o actualizados, {Concesiones} concesiones a roles semilla", alta, concesiones);
        }
        catch (MySqlConnector.MySqlException ex) when (ex.ErrorCode == MySqlConnector.MySqlErrorCode.NoSuchTable)
        {
            registro.LogWarning("No se registraron los permisos de los módulos: la base no tiene las tablas de CORE.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// Comprueba que la base tenga todas las migraciones (modo «solo verificar» de producción, ADR-014 D5). Es un puerto para que las
/// pruebas de arranque que no usan base puedan sustituirlo.
/// </summary>
public interface IVerificadorDeEsquema
{
    Task VerificarAsync(EjecutorMigraciones ejecutor, IEnumerable<ModuloDeclaracion> modulos, CancellationToken cancelacion);
}

/// <summary>La verificación real: la del ejecutor de migraciones.</summary>
public sealed class VerificadorDeEsquema : IVerificadorDeEsquema
{
    public Task VerificarAsync(EjecutorMigraciones ejecutor, IEnumerable<ModuloDeclaracion> modulos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(ejecutor);
        return ejecutor.VerificarAsync(modulos, cancelacion);
    }
}
