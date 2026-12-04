using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Plataforma.Fiscal.Aplicacion;

namespace Plataforma.Fiscal.Api;

/// <summary>
/// Carga los catálogos del SAT al arrancar si <c>Plataforma:Fiscal:CatalogosZip</c> apunta a un ZIP (SPEC-FIS-001 §6.1 punto 15). El instalador no define esa clave: al instalar y al actualizar corre
/// <c>cargar-catalogos-fiscales</c> con el ZIP que viaja con la versión; esta carga es para quien entregue el ZIP por configuración. Repetir el mismo archivo no hace nada; un fallo se registra y deja la versión anterior vigente. Sin la clave de configuración no hace nada ni ruido.
/// <para>
/// Nunca reactiva una versión reemplazada ni reemplaza la vigente por una publicación anterior: si alguien cargó después otro ZIP, ni un reinicio ni el instalador lo deshacen. Volver a una
/// versión anterior es un acto expreso (<c>cargar-catalogos-fiscales &lt;zip&gt; --reactivar</c>).
/// </para>
/// </summary>
internal sealed partial class CargaDeCatalogosAlArrancar(IServiceScopeFactory alcances, IConfiguration configuracion, ILogger<CargaDeCatalogosAlArrancar> registro) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken detener)
    {
        var ruta = configuracion["Plataforma:Fiscal:CatalogosZip"];
        if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta))
        {
            return;
        }

#pragma warning disable CA1031 // Un fallo de la carga no detiene el servidor: se registra y la versión anterior sigue vigente.
        try
        {
            await using var alcance = alcances.CreateAsyncScope();
            await using var archivo = File.OpenRead(ruta);
            var resultado = await alcance.ServiceProvider.GetRequiredService<CargadorDeCatalogos>().CargarSinReactivarAsync(archivo, detener);
            if (resultado.EsCorrecto)
            {
                LogCargado(registro, resultado.Valor.Filas, resultado.Valor.SinCambios);
            }
            else
            {
                LogFallo(registro, resultado.Error!.Codigo);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogExcepcion(registro, ex);
        }
#pragma warning restore CA1031
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Catálogos del SAT: {Filas} filas; sin cambios: {SinCambios}.")]
    private static partial void LogCargado(ILogger logger, int filas, bool sinCambios);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Catálogos del SAT: no se cargaron ({Codigo}); sigue la versión anterior.")]
    private static partial void LogFallo(ILogger logger, string codigo);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Catálogos del SAT: falló la carga; sigue la versión anterior.")]
    private static partial void LogExcepcion(ILogger logger, Exception ex);
}
