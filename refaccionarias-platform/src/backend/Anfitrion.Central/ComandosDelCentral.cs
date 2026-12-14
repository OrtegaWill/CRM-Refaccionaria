using Microsoft.Extensions.Options;
using Plataforma.Core.Aplicacion.Portal;

namespace Plataforma.Anfitrion.Central;

/// <summary>
/// Comandos del servidor central (SPEC-SYN-003 §11). <c>crear-operador --correo C --organizacion ID</c> migra lo pendiente y emite una invitación de un solo uso
/// para la primera cuenta del portal; el código se muestra una sola vez y solo se guarda su resumen. La organización debe existir (el operador vive en ella).
/// </summary>
public static class ComandosDelCentral
{
    public const string ComandoCrearOperador = "crear-operador";
    public const int Correcto = 0;
    public const int Fallido = 1;
    public const int UsoIncorrecto = 2;

    public static bool EsComando(string[] args) => args is { Length: > 0 } && args[0] == ComandoCrearOperador;

    public static async Task<int> EjecutarAsync(
        string[] args, TextWriter salida, TextWriter errores, Action<WebApplicationBuilder>? configurar = null, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(salida);
        ArgumentNullException.ThrowIfNull(errores);
        string? correo = null;
        Guid? organizacion = null;
        var valido = EsComando(args) && args.Length % 2 == 1;
        for (var i = 1; valido && i < args.Length; i += 2)
        {
            switch (args[i])
            {
                case "--correo":
                    correo = args[i + 1];
                    break;
                case "--organizacion" when Guid.TryParse(args[i + 1], out var id):
                    organizacion = id;
                    break;
                default:
                    valido = false;
                    break;
            }
        }

        if (!valido || correo is null || organizacion is null)
        {
            await errores.WriteLineAsync("Uso: " + ComandoCrearOperador + " --correo <correo> --organizacion <id>");
            return UsoIncorrecto;
        }

        var constructor = WebApplication.CreateBuilder();
        constructor.Configuration["Logging:LogLevel:Default"] = "Warning";
        configurar?.Invoke(constructor);
        await using var aplicacion = AnfitrionCentral.Construir(constructor);

        // El comando no arranca el anfitrión: valida aquí las llaves del portal, igual que el arranque (IT-606).
        try
        {
            _ = aplicacion.Services.GetRequiredService<IOptions<OpcionesDelPortal>>().Value;
        }
        catch (OptionsValidationException)
        {
            await errores.WriteLineAsync(OpcionesDelPortal.MensajeSinLlaves);
            return Fallido;
        }

        foreach (var migraciones in aplicacion.Services.GetServices<IHostedService>().OfType<MigracionesDelCentral>())
        {
            await migraciones.StartAsync(cancelacion);
        }

        await using var alcance = aplicacion.Services.CreateAsyncScope();
        var resultado = await alcance.ServiceProvider.GetRequiredService<CrearOperador>().EjecutarAsync(correo, organizacion.Value, cancelacion);
        if (!resultado.EsCorrecto)
        {
            await errores.WriteLineAsync(resultado.Error!.Codigo + ": " + resultado.Error.Mensaje);
            return Fallido;
        }

        await salida.WriteLineAsync("Invitación de un solo uso (se muestra una vez): " + resultado.Valor.Codigo);
        await salida.WriteLineAsync("Vence: " + resultado.Valor.VenceEn.ToString("u", System.Globalization.CultureInfo.InvariantCulture));
        return Correcto;
    }
}
