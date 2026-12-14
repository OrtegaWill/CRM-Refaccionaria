using System.Collections.Concurrent;
using System.Diagnostics;
using MySqlConnector;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>
/// IT-629: cuenta las órdenes que las peticiones HTTP ejecutan contra la base de la prueba mientras corre la acción. Solo entra la orden que desciende de la
/// actividad de una petición de ASP.NET: las tareas de fondo del anfitrión (envío al central, purgas, procesadores) usan la misma base pero no cuelgan de ninguna
/// petición, y el contador global del servidor (<c>Com_select</c>) además suma las de otras pruebas. Ninguna de esas puede mover la cuenta.
/// </summary>
internal static class OrdenesDeLaPeticion
{
    private const string Controlador = "MySqlConnector";
    private const string Anfitrion = "Microsoft.AspNetCore";

    public static async Task<int> ContarAsync(string cadena, Func<Task> accion)
    {
        var baseDeDatos = new MySqlConnectionStringBuilder(cadena).Database;
        var vistas = new ConcurrentQueue<string>();
        using var oyente = new ActivityListener
        {
            ShouldListenTo = origen => origen.Name is Controlador or Anfitrion,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a =>
            {
                if (a.Source.Name == Controlador && a.OperationName == "Execute" && EsDeUnaPeticion(a)
                    && a.TagObjects.Any(x => string.Equals(x.Value as string, baseDeDatos, StringComparison.Ordinal)))
                {
                    vistas.Enqueue(a.OperationName);
                }
            },
        };
        ActivitySource.AddActivityListener(oyente);
        await accion();

        // Una cuenta en cero haría pasar cualquier comparación entre dos mediciones.
        Assert.NotEmpty(vistas);
        return vistas.Count;
    }

    private static bool EsDeUnaPeticion(Activity actividad)
    {
        for (var padre = actividad.Parent; padre is not null; padre = padre.Parent)
        {
            if (padre.Source.Name == Anfitrion)
            {
                return true;
            }
        }

        return false;
    }
}
