using MySqlConnector;
using Plataforma.Herramientas.GeneradorDemo.Paquete;
using Plataforma.Herramientas.GeneradorDemo.Validacion;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>Entrada del generador. No usa instrucciones de nivel superior para no chocar con el <c>Program</c> del servidor que se levanta en proceso.</summary>
public static class Entrada
{
    private const string Uso =
        "Uso: generar --base demo_<nombre> --semilla <n> --dias <75> --fin AAAA-MM-DD --volumen propuesta --salida <carpeta> [--solo-maestros] [--migraciones <ruta>]\n"
        + "     validar --base demo_<nombre> --salida <carpeta> [--migraciones <ruta>]\n"
        + "     volcar --base demo_<nombre> --salida <carpeta> [--migraciones <ruta>]";

    /// <summary>SPEC-DEMO-001 §6.1. La cadena de MySQL solo por la variable de entorno; nunca como argumento.</summary>
    public static async Task<int> Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length == 0 || args[0] is not ("generar" or "validar" or "volcar"))
        {
            await Console.Error.WriteLineAsync(Uso);
            return CodigosDeSalida.UsoIncorrecto;
        }

        var cadena = Environment.GetEnvironmentVariable(Opciones.VariableDeConexion);
        if (args[0] == "generar")
        {
            var (opciones, error) = Opciones.Leer(args[1..]);
            if (opciones is null)
            {
                await Console.Error.WriteLineAsync(error);
                return CodigosDeSalida.UsoIncorrecto;
            }

            if (string.IsNullOrWhiteSpace(cadena))
            {
                await Console.Error.WriteLineAsync($"Falta la variable de entorno {Opciones.VariableDeConexion}.");
                return CodigosDeSalida.UsoIncorrecto;
            }

            return await new Generador(opciones, cadena, Console.Out, Console.Error).EjecutarAsync();
        }

        return await LecturaAsync(args[0], args[1..], cadena, Console.Out, Console.Error, Generador.EntornoDelProceso());
    }

    /// <summary><c>validar</c> y <c>volcar</c>: las mismas protecciones que <c>generar</c> (R6: prefijo <c>demo_</c>, servidor local o declarado) y solo leen la base.</summary>
    public static async Task<int> LecturaAsync(string mandato, IReadOnlyList<string> args, string? cadena, TextWriter salida, TextWriter errores, IReadOnlyDictionary<string, string?> entorno)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(salida);
        ArgumentNullException.ThrowIfNull(errores);
        ArgumentNullException.ThrowIfNull(entorno);
        var valores = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Count; i++)
        {
            if (args[i] is "--base" or "--salida" or "--migraciones" && i + 1 < args.Count)
            {
                valores[args[i]] = args[++i];
            }
            else
            {
                await errores.WriteLineAsync($"Opción desconocida o sin valor: {args[i]}");
                return CodigosDeSalida.UsoIncorrecto;
            }
        }

        if (!valores.TryGetValue("--base", out var baseDemo) || !valores.TryGetValue("--salida", out var carpeta) || string.IsNullOrWhiteSpace(cadena))
        {
            await errores.WriteLineAsync($"Faltan --base, --salida o la variable {Opciones.VariableDeConexion}.");
            return CodigosDeSalida.UsoIncorrecto;
        }

        if (!baseDemo.StartsWith(Opciones.PrefijoDeBase, StringComparison.Ordinal) || !baseDemo.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_'))
        {
            await errores.WriteLineAsync($"La base «{baseDemo}» no empieza con «{Opciones.PrefijoDeBase}»: se niega (R6).");
            return CodigosDeSalida.Proteccion;
        }

        if (Generador.VariablesDePlataforma(entorno) is { Count: > 0 } variables)
        {
            await errores.WriteLineAsync("Hay variables de entorno Plataforma__* (" + string.Join(", ", variables) + "): se niega (R6).");
            return CodigosDeSalida.Proteccion;
        }

        if (Protecciones.ServidorNoPermitido(cadena, entorno.GetValueOrDefault(Generador.VariableDeServidorDeclarado)) is { } rechazo)
        {
            await errores.WriteLineAsync(rechazo);
            return CodigosDeSalida.Proteccion;
        }

        var migraciones = valores.GetValueOrDefault("--migraciones") ?? entorno.GetValueOrDefault("PLATAFORMA_DEMO_MIGRACIONES") ?? Generador.BuscarMigraciones();
        if (migraciones is null || !Directory.Exists(migraciones))
        {
            await errores.WriteLineAsync("No se encontró la carpeta database/migrations; indíquela con --migraciones o PLATAFORMA_DEMO_MIGRACIONES.");
            return CodigosDeSalida.UsoIncorrecto;
        }

        try
        {
            if (mandato == "volcar")
            {
                return await Volcador.VolcarAsync(cadena, baseDemo, migraciones, carpeta, errores, CancellationToken.None);
            }

            var informe = await Validador.ValidarAsync(new MySqlConnectionStringBuilder(cadena) { Database = baseDemo }.ConnectionString, migraciones, carpeta, CancellationToken.None);
            await salida.WriteLineAsync($"Violaciones: {informe.Violaciones} en {informe.TotalDeReglas} reglas; verificar-datos: {informe.VeredictoDelServidor}.");
            return informe.Violaciones == 0 && informe.VeredictoDelServidor == "PASA" ? CodigosDeSalida.Correcto : CodigosDeSalida.Violaciones;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await errores.WriteLineAsync($"Falla inesperada ({ex.GetType().Name}).");
            return CodigosDeSalida.FallaDeRuta;
        }
    }
}
