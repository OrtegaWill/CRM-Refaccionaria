using Plataforma.Compartido;

namespace Plataforma.Inventarios.Dominio;

/// <summary>Validaciones de forma. Cada una agrega su error al detalle y devuelve el valor limpio.</summary>
public static class Validacion
{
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

    /// <summary>Identificador opcional que genera la terminal: puede faltar, pero no venir vacío.</summary>
    public static void IdentificadorDeTerminal(string campo, Guid? valor, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (valor == Guid.Empty)
        {
            errores.Add(new DetalleError(campo, "No puede ser un identificador vacío."));
        }
    }

    public static string? TextoOpcional(string campo, string? valor, int maximo, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        return string.IsNullOrWhiteSpace(valor) ? null : Texto(campo, valor, maximo, errores);
    }

    /// <summary>Cantidad mayor que cero, de cuatro decimales como máximo y que cabe en <c>DECIMAL(14,4)</c>.</summary>
    public static decimal CantidadPositiva(string campo, decimal? valor, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (valor is not { } v)
        {
            errores.Add(new DetalleError(campo, "Es obligatoria."));
            return 0m;
        }

        if (v <= 0)
        {
            errores.Add(new DetalleError(campo, "Debe ser mayor que cero."));
        }
        else if (Math.Round(v, 4) != v)
        {
            errores.Add(new DetalleError(campo, "Admite como máximo cuatro decimales."));
        }
        else if (v > 9_999_999_999.9999m)
        {
            errores.Add(new DetalleError(campo, "Es demasiado grande."));
        }

        return v;
    }

    /// <summary>Cantidad no negativa (un umbral o un conteo en cero), de cuatro decimales como máximo.</summary>
    public static decimal CantidadNoNegativa(string campo, decimal? valor, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (valor is not { } v)
        {
            errores.Add(new DetalleError(campo, "Es obligatoria."));
            return 0m;
        }

        if (v < 0)
        {
            errores.Add(new DetalleError(campo, "No puede ser negativa."));
        }
        else if (Math.Round(v, 4) != v)
        {
            errores.Add(new DetalleError(campo, "Admite como máximo cuatro decimales."));
        }
        else if (v > 9_999_999_999.9999m)
        {
            errores.Add(new DetalleError(campo, "Es demasiado grande."));
        }

        return v;
    }

    /// <summary>Costo unitario no negativo con cuatro decimales como máximo (<c>modelo-fisico</c> §2).</summary>
    public static decimal Costo(string campo, decimal? valor, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (valor is not { } v)
        {
            return 0m;
        }

        if (v < 0)
        {
            errores.Add(new DetalleError(campo, "No puede ser negativo."));
        }
        else if (Math.Round(v, 4) != v)
        {
            errores.Add(new DetalleError(campo, "Admite como máximo cuatro decimales."));
        }
        else if (v > 9_999_999_999.9999m)
        {
            errores.Add(new DetalleError(campo, "Es demasiado grande."));
        }

        return v;
    }
}
