using System.Collections;
using MySqlConnector;

namespace Plataforma.Herramientas.PreparadorDemo.Preparacion;

/// <summary>
/// Protección contra producción del preparador (SPEC-DEMO-001 R6, DEC-251): la configuración solo puede venir de las variables que el instalador
/// escribe en <c>servidor.env</c> (<c>instalar.sh</c>) o en el valor <c>Environment</c> del servicio (<c>instalar.ps1</c>), y la base de la cadena
/// debe empezar con <c>demo_</c>. Nunca muestra valores: solo nombres de variables y de la base.
/// </summary>
public static class GuardaDeEntorno
{
    public const string PrefijoDeBase = "demo_";

    /// <summary>Exactamente las claves <c>Plataforma__*</c> que escribe el instalador real; con este nombre exacto (sin prefijos y con estas mayúsculas).</summary>
    public static readonly IReadOnlySet<string> Permitidas = new HashSet<string>(StringComparer.Ordinal)
    {
        "Plataforma__BaseDatos__CadenaConexion",
        "Plataforma__Migraciones__Ruta",
        "Plataforma__Migraciones__EjecutarAlArrancar",
        "Plataforma__Https__Certificado",
        "Plataforma__Https__Contrasena",
        "Plataforma__Web__Ruta",
        "Plataforma__Archivos__Ruta",
        "Plataforma__Secretos__ArchivoDeLlave",
        "Plataforma__Sincronizacion__Versiones__ClavePublicaDeFirma",
    };

    /// <summary>
    /// Variables que el instalador escribe y la guarda deja pasar, pero que el preparador NO lee: <see cref="Permitidas"/> (lo único que se copia a la
    /// configuración) no las incluye. La llave del enlace además la fuerza a vacío <c>Preparador.Fijas</c>, para que el demo nunca quede con una ruta de
    /// llave real; la autoridad del central queda sin valor, que el servidor trata igual que vacío.
    /// </summary>
    public static readonly IReadOnlySet<string> Neutralizadas = new HashSet<string>(StringComparer.Ordinal)
    {
        "Plataforma__Sincronizacion__ArchivoDeClaveDelEnlace",
        "Plataforma__Sincronizacion__AutoridadDelCentral",
    };

    /// <summary>El entorno real del proceso, por nombre.</summary>
    public static Dictionary<string, string?> EntornoDelProceso()
    {
        var entorno = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
        {
            entorno[(string)variable.Key] = variable.Value as string;
        }

        return entorno;
    }

    /// <summary>
    /// Los nombres (nunca los valores) de las variables que configurarían la plataforma y no son de la lista permitida: <c>Plataforma__*</c> o
    /// <c>Plataforma:*</c>, con o sin <c>DOTNET_</c> o <c>ASPNETCORE_</c> (el anfitrión también los lee), sin distinguir mayúsculas.
    /// </summary>
    public static List<string> VariablesAjenas(IReadOnlyDictionary<string, string?> entorno)
    {
        ArgumentNullException.ThrowIfNull(entorno);
        return [.. entorno.Keys.Where(k => EsDePlataforma(k) && !Permitidas.Contains(k) && !Neutralizadas.Contains(k)).Order(StringComparer.Ordinal)];
    }

    private static bool EsDePlataforma(string nombre)
    {
        var sinPrefijo = nombre.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase) ? nombre[7..]
            : nombre.StartsWith("ASPNETCORE_", StringComparison.OrdinalIgnoreCase) ? nombre[11..]
            : nombre;
        return sinPrefijo.StartsWith("Plataforma__", StringComparison.OrdinalIgnoreCase) || sinPrefijo.StartsWith("Plataforma:", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>El nombre de la base de la cadena si es una base DEMO (<c>demo_</c> y solo minúsculas, dígitos y guion bajo); nulo si no lo es o la cadena no sirve.</summary>
    public static string? BaseDemo(string? cadena)
    {
        if (string.IsNullOrWhiteSpace(cadena))
        {
            return null;
        }

        string nombre;
        try
        {
            nombre = new MySqlConnectionStringBuilder(cadena).Database;
        }
        catch (ArgumentException)
        {
            return null;
        }

        return nombre.Length > PrefijoDeBase.Length && nombre.StartsWith(PrefijoDeBase, StringComparison.Ordinal)
            && nombre.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_')
            ? nombre
            : null;
    }
}
