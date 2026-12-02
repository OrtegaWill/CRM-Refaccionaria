using Plataforma.Compartido;

namespace Plataforma.Caja.Dominio;

/// <summary>Validaciones de forma de los cuerpos de POS (importes con dos decimales, textos acotados). Cada una agrega su error al mismo arreglo para responder todos juntos.</summary>
public static class Validacion
{
    public const int MaximoClaveDeForma = 20;

    public static bool TieneDosDecimales(decimal valor) => decimal.Round(valor, 2, MidpointRounding.AwayFromZero) == valor;

    public static decimal? Importe(string campo, decimal? valor, bool permitirCero, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (valor is null)
        {
            errores.Add(new DetalleError(campo, "Es obligatorio."));
            return null;
        }

        if (valor < 0m || (valor == 0m && !permitirCero) || !TieneDosDecimales(valor.Value) || valor > 999_999_999_999.99m)
        {
            errores.Add(new DetalleError(campo, permitirCero ? "Debe ser cero o mayor, con dos decimales." : "Debe ser mayor que cero, con dos decimales."));
            return null;
        }

        return valor;
    }

    public static string? Texto(string campo, string? valor, int maximo, bool obligatorio, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        var limpio = valor?.Trim();
        if (string.IsNullOrEmpty(limpio))
        {
            if (obligatorio)
            {
                errores.Add(new DetalleError(campo, "Es obligatorio."));
            }

            return null;
        }

        if (limpio.Length > maximo)
        {
            errores.Add(new DetalleError(campo, $"Máximo {maximo} caracteres."));
            return null;
        }

        return limpio;
    }

    public static Guid? Identificador(string campo, Guid? valor, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        if (valor is null || valor == Guid.Empty)
        {
            errores.Add(new DetalleError(campo, "Es obligatorio."));
            return null;
        }

        return valor;
    }
}
