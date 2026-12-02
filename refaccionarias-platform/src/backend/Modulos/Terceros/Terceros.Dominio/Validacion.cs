using Plataforma.Compartido;

namespace Plataforma.Terceros.Dominio;

/// <summary>Validaciones de forma de los campos de texto. Cada una agrega su error al detalle y devuelve el valor limpio.</summary>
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

    public static string? TextoOpcional(string campo, string? valor, int maximo, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        return string.IsNullOrWhiteSpace(valor) ? null : Texto(campo, valor, maximo, errores);
    }

    /// <summary>El identificador fiscal tal como se compara: sin espacios en los extremos y en mayúsculas. TER no valida su formato (lo hace FIS).</summary>
    public static string? IdentificadorFiscal(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim().ToUpperInvariant();
}
