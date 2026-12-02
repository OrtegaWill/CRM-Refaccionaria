using Plataforma.Compartido;

namespace Plataforma.Catalogo.Dominio;

/// <summary>Validaciones de forma de los campos de texto y de importe. Cada una agrega su error al detalle y devuelve el valor limpio.</summary>
public static class Validacion
{
    /// <summary>Texto obligatorio, recortado, sin caracteres de control y con un largo máximo.</summary>
    public static string Texto(string campo, string? valor, int maximo, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        var limpio = (valor ?? string.Empty).Trim();
        if (limpio.Length == 0)
        {
            errores.Add(new DetalleError(campo, "Es obligatorio."));
        }
        else if (limpio.Length > maximo)
        {
            errores.Add(new DetalleError(campo, $"No puede pasar de {maximo} caracteres."));
        }
        else if (limpio.Any(char.IsControl))
        {
            errores.Add(new DetalleError(campo, "No puede llevar caracteres de control."));
        }

        return limpio;
    }

    /// <summary>Texto opcional: vacío se vuelve nulo; lo demás se valida igual que <see cref="Texto"/>.</summary>
    public static string? TextoOpcional(string campo, string? valor, int maximo, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        return Texto(campo, valor, maximo, errores);
    }

    /// <summary>Un importe de dos decimales como máximo (BR-CAT-006) y que cabe en <c>DECIMAL(14,2)</c>.</summary>
    public static decimal Importe(string campo, decimal? valor, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (valor is not { } v)
        {
            errores.Add(new DetalleError(campo, "Es obligatorio."));
            return 0m;
        }

        if (Math.Round(v, ReglasDePrecio.Decimales) != v)
        {
            errores.Add(new DetalleError(campo, "Admite como máximo dos decimales."));
        }
        else if (v > 999_999_999_999.99m || v < -999_999_999_999.99m)
        {
            errores.Add(new DetalleError(campo, "Es demasiado grande."));
        }

        return v;
    }
}
