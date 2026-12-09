using System.Globalization;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>Las opciones del mandato <c>generar</c> (SPEC-DEMO-001 §6.1). La cadena de MySQL nunca es una opción: solo la variable de entorno.</summary>
public sealed record Opciones(
    string Base,
    int Semilla,
    int Dias,
    DateOnly Fin,
    string Volumen,
    string Salida,
    bool SoloMaestros,
    string? Migraciones,
    string? Catalogos = null)
{
    public const string VariableDeConexion = "PLATAFORMA_DEMO_MYSQL";
    public const string PrefijoDeBase = "demo_";

    /// <summary>Lee las opciones de <c>generar</c>; devuelve el texto del error de uso o nulo.</summary>
    public static (Opciones? Opciones, string? Error) Leer(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var valores = new Dictionary<string, string>(StringComparer.Ordinal);
        var soloMaestros = false;
        for (var i = 0; i < args.Count; i++)
        {
            var clave = args[i];
            if (clave == "--solo-maestros")
            {
                soloMaestros = true;
            }
            else if (clave is "--base" or "--semilla" or "--dias" or "--fin" or "--volumen" or "--salida" or "--migraciones" or "--catalogos" && i + 1 < args.Count)
            {
                valores[clave] = args[++i];
            }
            else
            {
                return (null, $"Opción desconocida o sin valor: {clave}");
            }
        }

        foreach (var obligatoria in new[] { "--base", "--semilla", "--fin", "--salida" })
        {
            if (!valores.ContainsKey(obligatoria))
            {
                return (null, $"Falta {obligatoria}.");
            }
        }

        if (!int.TryParse(valores["--semilla"], NumberStyles.None, CultureInfo.InvariantCulture, out var semilla))
        {
            return (null, "--semilla debe ser un entero.");
        }

        var dias = 75;
        if (valores.TryGetValue("--dias", out var textoDias) && (!int.TryParse(textoDias, NumberStyles.None, CultureInfo.InvariantCulture, out dias) || dias is < 1 or > 365))
        {
            return (null, "--dias debe ser un entero de 1 a 365.");
        }

        if (!DateOnly.TryParseExact(valores["--fin"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fin))
        {
            return (null, "--fin debe tener la forma AAAA-MM-DD.");
        }

        return (new Opciones(valores["--base"], semilla, dias, fin, valores.GetValueOrDefault("--volumen") ?? "propuesta", valores["--salida"], soloMaestros, valores.GetValueOrDefault("--migraciones"), valores.GetValueOrDefault("--catalogos")), null);
    }

    /// <summary>El día 0 del historial: <c>fin − días</c>.</summary>
    public DateOnly Dia0 => Fin.AddDays(-Dias);
}
