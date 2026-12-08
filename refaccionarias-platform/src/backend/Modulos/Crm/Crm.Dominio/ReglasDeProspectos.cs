using Plataforma.Compartido;

namespace Plataforma.Crm.Dominio;

/// <summary>Reglas puras del prospecto (SPEC-CRM-002 §4 y §6.1): largos de los datos comerciales, que son texto libre (lista de orígenes y escala de calificación: pendiente de dato).</summary>
public static class ReglasDeProspectos
{
    public const int MaximoOrigen = 80;
    public const int MaximoInteres = 500;
    public const int MaximoCalificacion = 40;

    public const string RolProspecto = "prospecto";
    public const string RolCliente = "cliente";

    /// <summary>Texto opcional recortado: vacío es «sin dato» (nulo); más largo que el máximo agrega su error.</summary>
    public static string? TextoOpcional(string campo, string? valor, int maximo, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        var limpio = valor?.Trim();
        if (string.IsNullOrEmpty(limpio))
        {
            return null;
        }

        if (limpio.Length > maximo)
        {
            errores.Add(new DetalleError(campo, $"Admite hasta {maximo} caracteres."));
        }

        return limpio;
    }
}
