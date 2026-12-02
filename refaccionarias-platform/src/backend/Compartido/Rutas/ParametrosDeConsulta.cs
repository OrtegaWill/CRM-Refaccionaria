using System.Globalization;
using Microsoft.AspNetCore.Http;

namespace Plataforma.Compartido.Rutas;

/// <summary>
/// Lectura de los parámetros de la cadena de consulta. Un parámetro ausente o vacío vale nulo; uno presente con un valor que no tiene la
/// forma esperada hace la petición inválida (400): ninguna ruta lo ignora en silencio.
/// </summary>
public static class ParametrosDeConsulta
{
    public static string? Texto(HttpContext http, string nombre)
    {
        ArgumentNullException.ThrowIfNull(http);
        var valor = http.Request.Query[nombre].ToString().Trim();
        return valor.Length == 0 ? null : valor;
    }

    public static bool TryGuid(HttpContext http, string nombre, out Guid? valor)
    {
        var texto = Texto(http, nombre);
        valor = null;
        if (texto is null)
        {
            return true;
        }

        if (!Guid.TryParse(texto, out var g))
        {
            return false;
        }

        valor = g;
        return true;
    }

    public static bool TryBooleano(HttpContext http, string nombre, out bool? valor)
    {
        var texto = Texto(http, nombre);
        valor = null;
        if (texto is null)
        {
            return true;
        }

        if (!bool.TryParse(texto, out var b))
        {
            return false;
        }

        valor = b;
        return true;
    }

    public static bool TryFecha(HttpContext http, string nombre, out DateTimeOffset? valor)
    {
        var texto = Texto(http, nombre);
        valor = null;
        if (texto is null)
        {
            return true;
        }

        if (!DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var f))
        {
            return false;
        }

        valor = f;
        return true;
    }

    public static bool TryEntero(HttpContext http, string nombre, out int? valor)
    {
        var texto = Texto(http, nombre);
        valor = null;
        if (texto is null)
        {
            return true;
        }

        if (!int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
        {
            return false;
        }

        valor = n;
        return true;
    }
}
