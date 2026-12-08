using System.Globalization;
using MySqlConnector;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>Protecciones de los mandatos (SPEC-DEMO-001 R6 y R9; hallazgos m9 y m10 del revisor de D1).</summary>
public static class Protecciones
{
    private static readonly HashSet<string> ServidoresLocales = new(StringComparer.OrdinalIgnoreCase) { "localhost", "127.0.0.1", "::1", "[::1]" };

    /// <summary>
    /// m9: los <c>appsettings*.json</c> de la carpeta del ejecutable. El servidor en proceso lee configuración antes de <c>Build()</c>, cuando la
    /// limpieza de fuentes del anfitrión aún no se aplicó; con uno de ellos podría registrar el PAC real.
    /// </summary>
    public static List<string> ArchivosDeConfiguracion(string carpeta)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(carpeta);
        return Directory.Exists(carpeta)
            ? [.. Directory.EnumerateFiles(carpeta, "appsettings*.json", SearchOption.TopDirectoryOnly).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>
    /// m10: el texto del rechazo si el servidor de la cadena no es local ni el declarado (<c>servidor:puerto</c>); nulo si se admite. Nunca devuelve la
    /// cadena ni la contraseña: solo servidor y puerto.
    /// </summary>
    public static string? ServidorNoPermitido(string cadena, string? declarado)
    {
        MySqlConnectionStringBuilder datos;
        try
        {
            datos = new MySqlConnectionStringBuilder(cadena);
        }
        catch (ArgumentException)
        {
            return "La cadena de PLATAFORMA_DEMO_MYSQL no es válida.";
        }

        var servidores = datos.Server.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (servidores.Length == 0)
        {
            return "La cadena de PLATAFORMA_DEMO_MYSQL no tiene servidor.";
        }

        if (datos.ConnectionProtocol == MySqlConnectionProtocol.UnixSocket || servidores.All(ServidoresLocales.Contains))
        {
            return null;
        }

        var puerto = datos.Port.ToString(CultureInfo.InvariantCulture);
        if (!string.IsNullOrWhiteSpace(declarado) && servidores.Length == 1 && string.Equals(declarado.Trim(), $"{servidores[0]}:{puerto}", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return $"El servidor MySQL «{string.Join(",", servidores)}:{puerto}» no es local ni el declarado en {Generador.VariableDeServidorDeclarado}: el generador se niega (R6).";
    }
}
