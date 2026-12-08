namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>Entrada del generador. No usa instrucciones de nivel superior para no chocar con el <c>Program</c> del servidor que se levanta en proceso.</summary>
public static class Entrada
{
    /// <summary>SPEC-DEMO-001 §6.1. La cadena de MySQL solo por la variable de entorno; nunca como argumento.</summary>
    public static async Task<int> Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length == 0 || args[0] != "generar")
        {
            await Console.Error.WriteLineAsync("Uso: generar --base demo_<nombre> --semilla <n> --dias <75> --fin AAAA-MM-DD --volumen propuesta --salida <carpeta> [--solo-maestros]");
            return CodigosDeSalida.UsoIncorrecto;
        }

        var (opciones, error) = Opciones.Leer(args[1..]);
        if (opciones is null)
        {
            await Console.Error.WriteLineAsync(error);
            return CodigosDeSalida.UsoIncorrecto;
        }

        var cadena = Environment.GetEnvironmentVariable(Opciones.VariableDeConexion);
        if (string.IsNullOrWhiteSpace(cadena))
        {
            await Console.Error.WriteLineAsync($"Falta la variable de entorno {Opciones.VariableDeConexion}.");
            return CodigosDeSalida.UsoIncorrecto;
        }

        return await new Generador(opciones, cadena, Console.Out, Console.Error).EjecutarAsync();
    }
}
