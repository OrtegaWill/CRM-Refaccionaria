using Plataforma.Anfitrion.Sucursal;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Core.Aplicacion.Licencias;

// Los comandos del servidor (codigo-primera-pc, desbloquear-usuario) corren en este mismo ejecutable y no abren el servidor HTTP.
if (ComandosDelServidor.EsComando(args))
{
    return await ComandosDelServidor.EjecutarAsync(args, Console.Out, Console.Error);
}

if (ComandoDeLicencia.EsComando(args))
{
    return await ComandoDeLicencia.EjecutarAsync(args, Console.Out, Console.Error);
}

var constructor = WebApplication.CreateBuilder(args);
var aplicacion = AnfitrionSucursal.Construir(constructor, ModulosDeSucursal.Todos);
await aplicacion.RunAsync();
return 0;

/// <summary>Necesario para que las pruebas de integración levanten el anfitrión.</summary>
public partial class Program;

namespace Plataforma.Anfitrion.Sucursal.Comandos
{
    /// <summary>
    /// <c>instalar-licencia &lt;archivo&gt;</c> (SPEC-SYN-004 §8; IT-599, punto 8): instala en la sucursal, sin servidor HTTP, el archivo de licencia con el mismo caso
    /// de uso que la pantalla, para la única organización de la instalación. No migra: la base debe estar al día. Salida: 0 instalada (o sin cambios),
    /// 1 rechazada (sigue la anterior), 2 uso incorrecto.
    /// </summary>
    public static class ComandoDeLicencia
    {
        public const string Nombre = "instalar-licencia";

        public static bool EsComando(string[] args) => args is { Length: > 0 } && args[0] == Nombre;

        /// <param name="args">El comando y la ruta del archivo.</param>
        /// <param name="salida">Donde se escribe el resultado.</param>
        /// <param name="errores">Donde se escriben los errores.</param>
        /// <param name="configurar">Ajuste de la configuración antes de construir el anfitrión (las pruebas la dan en memoria).</param>
        /// <param name="cancelacion">Cancelación del comando.</param>
        public static async Task<int> EjecutarAsync(
            string[] args, TextWriter salida, TextWriter errores, Action<WebApplicationBuilder>? configurar = null, CancellationToken cancelacion = default)
        {
            ArgumentNullException.ThrowIfNull(args);
            ArgumentNullException.ThrowIfNull(salida);
            ArgumentNullException.ThrowIfNull(errores);
            if (args.Length != 2 || string.IsNullOrWhiteSpace(args[1]))
            {
                await errores.WriteLineAsync("Uso: " + Nombre + " <archivo>");
                return 2;
            }

            if (!File.Exists(args[1]))
            {
                await errores.WriteLineAsync("No existe el archivo de licencia: " + args[1]);
                return 2;
            }

            var archivo = await File.ReadAllTextAsync(args[1], cancelacion);
            var constructor = WebApplication.CreateBuilder();
            constructor.Configuration["Logging:LogLevel:Default"] = "Warning";
            configurar?.Invoke(constructor);
            constructor.Configuration["Plataforma:Fiscal:CatalogosZip"] = string.Empty;
            await using var anfitrion = AnfitrionSucursal.Construir(constructor, ModulosDeSucursal.Todos);
            await using var alcance = anfitrion.Services.CreateAsyncScope();
            var resultado = await alcance.ServiceProvider.GetRequiredService<InstalarLicencia>().InstalarDesdeElServidorAsync(archivo, cancelacion);
            if (!resultado.EsCorrecto)
            {
                await errores.WriteLineAsync(resultado.Error!.Codigo + ": " + resultado.Error.Mensaje + " " + string.Join(" ", resultado.Error.Detalle.Select(d => d.Mensaje)));
                return 1;
            }

            await salida.WriteLineAsync(
                (resultado.Valor.Cambio ? "Licencia instalada: " : "La licencia ya estaba instalada: ")
                + resultado.Valor.Numero.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return 0;
        }
    }
}
