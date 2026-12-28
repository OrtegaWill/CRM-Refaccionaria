using System.Text.RegularExpressions;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>
/// Secretos en claro dentro del volcado (SPEC-DEMO-001 R5, CP-DEMO-206). Un código de activación son 8 dígitos al azar, como las claves de los
/// catálogos públicos del SAT que la demo carga a propósito (IT-471): solo para los códigos se omiten las líneas que cargan <c>fis_catalogo_valor</c>
/// y los dígitos que forman parte de un número más largo. Cualquier otro secreto se busca en todo el volcado.
/// </summary>
internal static class BusquedaDeSecretos
{
    private const string CargaDelCatalogo = "INSERT INTO `fis_catalogo_valor` ";

    /// <summary>Los secretos que aparecen en el volcado.</summary>
    public static string[] Fugas(string volcado, IEnumerable<string> secretos)
    {
        var fueraDelCatalogo = string.Join('\n', volcado.Split('\n').Where(l => !l.StartsWith(CargaDelCatalogo, StringComparison.Ordinal)));
        return [.. secretos.Where(s => EsCodigoDeActivacion(s)
            ? Regex.IsMatch(fueraDelCatalogo, $"(?<![0-9]){s}(?![0-9])", RegexOptions.CultureInvariant)
            : volcado.Contains(s, StringComparison.Ordinal))];
    }

    private static bool EsCodigoDeActivacion(string secreto) => secreto.Length == 8 && secreto.All(char.IsAsciiDigit);
}
