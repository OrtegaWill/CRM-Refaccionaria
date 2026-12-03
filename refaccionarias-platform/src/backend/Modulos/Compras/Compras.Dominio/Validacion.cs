using Plataforma.Compartido;

namespace Plataforma.Compras.Dominio;

/// <summary>Validaciones de forma. Cada una agrega su error al detalle y devuelve el valor limpio.</summary>
public static class Validacion
{
    public const decimal Maximo = 9_999_999_999.9999m;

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

    public static string? TextoOpcional(string campo, string? valor, int maximo, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        return string.IsNullOrWhiteSpace(valor) ? null : Texto(campo, valor, maximo, errores);
    }

    /// <summary>Observaciones: texto libre con saltos de línea, sin otros caracteres de control.</summary>
    public static string? Observaciones(string campo, string? valor, int maximo, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var limpio = valor.Trim();
        if (limpio.Length > maximo)
        {
            errores.Add(new DetalleError(campo, $"No puede pasar de {maximo} caracteres."));
        }
        else if (limpio.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
        {
            errores.Add(new DetalleError(campo, "No puede llevar caracteres de control."));
        }

        return limpio;
    }

    public static Guid Identificador(string campo, Guid? valor, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (valor is not { } g || g == Guid.Empty)
        {
            errores.Add(new DetalleError(campo, "Es obligatorio."));
            return Guid.Empty;
        }

        return g;
    }

    /// <summary>Cantidad mayor que cero, de cuatro decimales como máximo y que cabe en <c>DECIMAL(14,4)</c>.</summary>
    public static decimal CantidadPositiva(string campo, decimal? valor, List<DetalleError> errores) => Cantidad(campo, valor, false, errores);

    public static decimal CantidadNoNegativa(string campo, decimal? valor, List<DetalleError> errores) => Cantidad(campo, valor, true, errores);

    private static decimal Cantidad(string campo, decimal? valor, bool admiteCero, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (valor is not { } v)
        {
            errores.Add(new DetalleError(campo, "Es obligatoria."));
            return 0m;
        }

        if (v < 0 || (v == 0 && !admiteCero))
        {
            errores.Add(new DetalleError(campo, admiteCero ? "No puede ser negativa." : "Debe ser mayor que cero."));
        }
        else if (Math.Round(v, 4) != v)
        {
            errores.Add(new DetalleError(campo, "Admite como máximo cuatro decimales."));
        }
        else if (v > Maximo)
        {
            errores.Add(new DetalleError(campo, "Es demasiado grande."));
        }

        return v;
    }

    /// <summary>Costo unitario de cero en adelante con cuatro decimales como máximo (<c>modelo-fisico</c> §2).</summary>
    public static decimal Costo(string campo, decimal? valor, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (valor is not { } v)
        {
            errores.Add(new DetalleError(campo, "Es obligatorio."));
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
        else if (v > Maximo)
        {
            errores.Add(new DetalleError(campo, "Es demasiado grande."));
        }

        return v;
    }
}
