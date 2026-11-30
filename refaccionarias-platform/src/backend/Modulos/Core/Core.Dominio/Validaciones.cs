using System.Text.RegularExpressions;
using Plataforma.Compartido;

namespace Plataforma.Core.Dominio;

/// <summary>Validaciones de forma compartidas por las entidades de CORE.</summary>
public static partial class Validaciones
{
    [GeneratedRegex("^[A-Z]{3}$")]
    private static partial Regex FormatoMoneda();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_+\-]*(/[A-Za-z0-9_+\-]+)+$")]
    private static partial Regex FormatoZonaIana();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Espacios();

    /// <summary>Texto obligatorio, sin espacios en los extremos y con longitud máxima. Devuelve el texto limpio.</summary>
    public static string Texto(string campo, string? valor, int maximo, List<DetalleError> errores)
    {
        var limpio = (valor ?? string.Empty).Trim();
        if (limpio.Length == 0)
        {
            errores.Add(new DetalleError(campo, "Es obligatorio."));
        }
        else if (limpio.Length > maximo)
        {
            errores.Add(new DetalleError(campo, $"No puede pasar de {maximo} caracteres."));
        }

        return limpio;
    }

    /// <summary>Sin espacios y en mayúsculas. CORE no valida su formato: eso es del módulo fiscal del país (IT-004, P6).</summary>
    public static string IdentificadorFiscal(string? valor, List<DetalleError> errores)
    {
        var normalizado = Espacios().Replace(valor ?? string.Empty, string.Empty).ToUpperInvariant();
        if (normalizado.Length == 0)
        {
            errores.Add(new DetalleError("identificadorFiscal", "Es obligatorio."));
        }
        else if (normalizado.Length > 50)
        {
            errores.Add(new DetalleError("identificadorFiscal", "No puede pasar de 50 caracteres."));
        }

        return normalizado;
    }

    /// <summary>Código ISO 4217: tres letras, en mayúsculas. El catálogo de monedas llega con SPEC-CORE-002.</summary>
    public static string Moneda(string? valor, List<DetalleError> errores)
    {
        var normalizada = (valor ?? string.Empty).Trim().ToUpperInvariant();
        if (!FormatoMoneda().IsMatch(normalizada))
        {
            errores.Add(new DetalleError("moneda", "Debe ser un código ISO 4217 de tres letras, por ejemplo MXN."));
        }

        return normalizada;
    }

    /// <summary>Identificador de zona horaria IANA (por ejemplo America/Mexico_City) que el sistema reconoce.</summary>
    public static string ZonaHoraria(string? valor, List<DetalleError> errores)
    {
        var limpia = (valor ?? string.Empty).Trim();
        if (!EsZonaIanaConocida(limpia))
        {
            errores.Add(new DetalleError("zonaHoraria", "Debe ser un identificador de zona horaria IANA válido, por ejemplo America/Mexico_City."));
        }

        return limpia;
    }

    public static bool EsZonaIanaConocida(string identificador)
    {
        if (identificador.Length > 64 || (identificador != "UTC" && !FormatoZonaIana().IsMatch(identificador)))
        {
            return false;
        }

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(identificador);
            return true;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return false;
        }
    }
}
