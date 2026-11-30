using Plataforma.Compartido;

namespace Plataforma.Core.Dominio;

/// <summary>
/// Política provisional de contraseña (IT-005 P7): longitud mínima y un máximo que evita derivar textos enormes. La política
/// definitiva es un parámetro de SPEC-CORE-002; el mínimo llega aquí por configuración.
/// </summary>
public static class PoliticaDeContrasena
{
    public const int LongitudMinimaPorOmision = 10;

    public const int LongitudMaxima = 200;

    public static void Validar(string campo, string? contrasena, int longitudMinima, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        var longitud = contrasena?.Length ?? 0;
        if (longitud < longitudMinima)
        {
            errores.Add(new DetalleError(campo, $"Debe tener al menos {longitudMinima} caracteres."));
        }
        else if (longitud > LongitudMaxima)
        {
            errores.Add(new DetalleError(campo, $"No puede pasar de {LongitudMaxima} caracteres."));
        }
    }
}
