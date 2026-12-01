using System.Globalization;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Core.Aplicacion;
using Plataforma.Sincronizacion.Aplicacion;

namespace Plataforma.Anfitrion.Sucursal.Comandos;

/// <summary>
/// Comandos del servidor, en el mismo ejecutable que el servidor y sin abrir el servidor HTTP (SPEC-SYN-001 §6.1.5, ADR-016 punto 9,
/// DEC-101). Quien los corre ya tiene acceso al servidor, así que no hay sesión ni permiso. Funcionan en Windows y en Linux y no usan
/// la red: solo la base de la sucursal. Hacen las mismas verificaciones de arranque que el servidor (configuración, esquema).
/// <list type="bullet">
/// <item><c>codigo-primera-pc --nombre &lt;n&gt; --tipo &lt;t&gt; [--sucursal &lt;código&gt;] [--confirmar]</c></item>
/// <item><c>desbloquear-usuario --nombre-acceso &lt;n&gt;</c></item>
/// </list>
/// Códigos de salida: 0 correcto; 1 la regla lo rechazó; 2 uso incorrecto; 3 pide confirmación (<c>--confirmar</c>).
/// </summary>
public static class ComandosDelServidor
{
    public const string PrimeraPc = "codigo-primera-pc";
    public const string DesbloquearUsuario = "desbloquear-usuario";

    public const int Correcto = 0;
    public const int Rechazado = 1;
    public const int UsoIncorrecto = 2;
    public const int NecesitaConfirmacion = 3;

    /// <summary>Categoría con la que los comandos dejan su rastro en el registro del servidor.</summary>
    public const string CategoriaDeRegistro = "Plataforma.Comandos";

    public static bool EsComando(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Length > 0 && args[0] is PrimeraPc or DesbloquearUsuario;
    }

    /// <param name="args">El comando y sus opciones.</param>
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
        if (!EsComando(args))
        {
            await errores.WriteLineAsync("Comando desconocido. Comandos: " + PrimeraPc + ", " + DesbloquearUsuario + ".");
            return UsoIncorrecto;
        }

        var comando = args[0];
        var opciones = LeerOpciones(args.AsSpan(1), out var errorDeUso);
        if (errorDeUso is null)
        {
            errorDeUso = comando == PrimeraPc ? ValidarPrimeraPc(opciones) : ValidarDesbloqueo(opciones);
        }

        if (errorDeUso is not null)
        {
            await errores.WriteLineAsync(errorDeUso);
            await errores.WriteLineAsync(Uso(comando));
            return UsoIncorrecto;
        }

        // Sin argumentos: las opciones del comando no son configuración del anfitrión.
        var constructor = WebApplication.CreateBuilder();
        constructor.Configuration["Logging:LogLevel:Default"] = "Warning";
        constructor.Configuration[$"Logging:LogLevel:{CategoriaDeRegistro}"] = "Information";
        configurar?.Invoke(constructor);
        await using var anfitrion = AnfitrionSucursal.Construir(constructor, ModulosDeSucursal.Todos);

        try
        {
            // Solo las verificaciones y migraciones de la plataforma; no se inicia el servidor HTTP.
            foreach (var servicio in anfitrion.Services.GetServices<IHostedService>().Where(s => s.GetType().Namespace?.StartsWith("Plataforma.", StringComparison.Ordinal) == true))
            {
                await servicio.StartAsync(cancelacion);
            }
        }
        catch (ArranqueInvalidoException ex)
        {
            await errores.WriteLineAsync("El servidor no está bien configurado: " + string.Join(" | ", ex.Problemas));
            return Rechazado;
        }

        await using var alcance = anfitrion.Services.CreateAsyncScope();
        var registro = alcance.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(CategoriaDeRegistro);
        return comando == PrimeraPc
            ? await EjecutarPrimeraPcAsync(alcance.ServiceProvider, opciones, salida, errores, registro, cancelacion)
            : await EjecutarDesbloqueoAsync(alcance.ServiceProvider, opciones, salida, errores, registro, cancelacion);
    }

    private static async Task<int> EjecutarPrimeraPcAsync(
        IServiceProvider servicios, Dictionary<string, string?> opciones, TextWriter salida, TextWriter errores, ILogger registro, CancellationToken cancelacion)
    {
        var resultado = await servicios.GetRequiredService<GenerarCodigoDeLaPrimeraPc>().EjecutarAsync(
            opciones["--nombre"], opciones["--tipo"], opciones.GetValueOrDefault("--sucursal"), opciones.ContainsKey("--confirmar"), cancelacion);
        if (!resultado.EsCorrecto)
        {
            await errores.WriteLineAsync($"No se registró la PC: {resultado.Error!.Mensaje}");
            foreach (var detalle in resultado.Error.Detalle)
            {
                await errores.WriteLineAsync($"  {detalle.Campo}: {detalle.Mensaje}");
            }

            return Rechazado;
        }

        var primera = resultado.Valor;
        switch (primera.Rechazo)
        {
            case RechazoDePrimeraPc.SinSucursal:
                await errores.WriteLineAsync("No hay una sucursal activa donde registrar la PC (o el código de --sucursal no existe).");
                return Rechazado;
            case RechazoDePrimeraPc.SucursalAmbigua:
                await errores.WriteLineAsync("Hay más de una sucursal activa; indique cuál con --sucursal <código>: " + string.Join(", ", primera.Sucursales) + ".");
                return Rechazado;
            case RechazoDePrimeraPc.NecesitaConfirmacion:
                await errores.WriteLineAsync(
                    "La sucursal ya tiene una PC activa. Si necesita otra PC (por ejemplo, para recuperarse), repita el comando con --confirmar.");
                return NecesitaConfirmacion;
            default:
                break;
        }

        var pc = primera.Pc!;
        // El código en claro solo va a la consola de quien lo pidió, nunca al registro del servidor.
        registro.LogInformation("Comando {Comando}: PC {DispositivoId} ({Nombre}, {Tipo}) registrada en la sucursal {Sucursal}", PrimeraPc, pc.DispositivoId, pc.Nombre, pc.Tipo, pc.SucursalCodigo);
        await salida.WriteLineAsync($"PC registrada: {pc.Nombre} ({pc.Tipo}) en la sucursal {pc.SucursalCodigo}.");
        await salida.WriteLineAsync($"Código de activación: {pc.Codigo}");
        await salida.WriteLineAsync($"Vence: {pc.VenceEn.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)} (15 minutos, un solo uso).");
        return Correcto;
    }

    private static async Task<int> EjecutarDesbloqueoAsync(
        IServiceProvider servicios, Dictionary<string, string?> opciones, TextWriter salida, TextWriter errores, ILogger registro, CancellationToken cancelacion)
    {
        var resultado = await servicios.GetRequiredService<DesbloquearDesdeElServidor>().EjecutarAsync(opciones["--nombre-acceso"], cancelacion);
        if (!resultado.EsCorrecto)
        {
            await errores.WriteLineAsync($"No se desbloqueó al usuario: {resultado.Error!.Mensaje}");
            foreach (var detalle in resultado.Error.Detalle)
            {
                await errores.WriteLineAsync($"  {detalle.Campo}: {detalle.Mensaje}");
            }

            return Rechazado;
        }

        var usuario = resultado.Valor;
        registro.LogInformation("Comando {Comando}: usuario {UsuarioId} liberado del bloqueo por intentos", DesbloquearUsuario, usuario.Id);
        await salida.WriteLineAsync($"Usuario {usuario.NombreAcceso} desbloqueado. Sus contadores de intentos quedaron en cero; la contraseña no cambió.");
        return Correcto;
    }

    private static string? ValidarPrimeraPc(Dictionary<string, string?> opciones) =>
        Falta(opciones, "--nombre") ?? Falta(opciones, "--tipo") ?? Desconocidas(opciones, ["--nombre", "--tipo", "--sucursal", "--confirmar"]);

    private static string? ValidarDesbloqueo(Dictionary<string, string?> opciones) =>
        Falta(opciones, "--nombre-acceso") ?? Desconocidas(opciones, ["--nombre-acceso"]);

    private static string? Falta(Dictionary<string, string?> opciones, string nombre) =>
        opciones.TryGetValue(nombre, out var valor) && !string.IsNullOrWhiteSpace(valor) ? null : $"Falta la opción {nombre}.";

    private static string? Desconocidas(Dictionary<string, string?> opciones, string[] validas) =>
        opciones.Keys.FirstOrDefault(k => !validas.Contains(k)) is { } rara ? $"Opción desconocida: {rara}." : null;

    private static string Uso(string comando) => comando == PrimeraPc
        ? "Uso: codigo-primera-pc --nombre <nombre> --tipo <caja|mostrador|almacen|administracion|taller> [--sucursal <código>] [--confirmar]"
        : "Uso: desbloquear-usuario --nombre-acceso <nombre de acceso>";

    /// <summary>Lee <c>--opcion valor</c>, <c>--opcion=valor</c> y las opciones sin valor (<c>--confirmar</c>).</summary>
    private static Dictionary<string, string?> LeerOpciones(ReadOnlySpan<string> args, out string? error)
    {
        error = null;
        var opciones = new Dictionary<string, string?>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            var actual = args[i];
            if (!actual.StartsWith("--", StringComparison.Ordinal))
            {
                error = $"Argumento inesperado: {actual}.";
                return opciones;
            }

            var igual = actual.IndexOf('=', StringComparison.Ordinal);
            if (igual > 0)
            {
                opciones[actual[..igual]] = actual[(igual + 1)..];
            }
            else if (actual == "--confirmar")
            {
                opciones[actual] = null;
            }
            else if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                opciones[actual] = args[++i];
            }
            else
            {
                error = $"Falta el valor de {actual}.";
                return opciones;
            }
        }

        return opciones;
    }
}
