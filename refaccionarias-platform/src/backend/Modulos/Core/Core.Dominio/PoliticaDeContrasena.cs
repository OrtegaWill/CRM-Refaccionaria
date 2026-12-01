using System.Globalization;
using Plataforma.Compartido;

namespace Plataforma.Core.Dominio;

/// <summary>
/// Política de contraseña (DEC-085, SC-008): largo de 4 a 8 caracteres sin exigir caracteres especiales, sin el nombre de acceso,
/// sin ser una contraseña común y sin repetir la última. Los topes de largo son valores de <c>OpcionesDeSesion</c>; aquí viven los
/// valores por omisión y el tope duro que evita derivar textos enormes. La regla «repetida» se comprueba aparte
/// (<see cref="EsRepetida"/>) porque compara con la derivación guardada y cuesta una derivación.
/// </summary>
public static class PoliticaDeContrasena
{
    public const int LongitudMinimaPorOmision = 4;

    public const int LongitudMaximaPorOmision = 8;

    /// <summary>Tope duro, sea cual sea la configuración: una contraseña más larga nunca se deriva.</summary>
    public const int LongitudMaxima = 200;

    // Códigos de regla que viajan en el detalle del error 422 (IT-015, contratos nuevos).
    public const string ReglaLargo = "largo";
    public const string ReglaContieneUsuario = "contiene-usuario";
    public const string ReglaComun = "comun";
    public const string ReglaRepetida = "repetida";

    private const string RecursoDeComunes = "Plataforma.Core.Dominio.contrasenas-comunes.txt";

    private static readonly Lazy<HashSet<string>> Comunes = new(CargarComunes);

    /// <summary>
    /// Valida las reglas que no necesitan derivar: largo, nombre de acceso y contraseña común. Agrega un detalle por regla
    /// incumplida, con el código de la regla en el mensaje (<see cref="ReglaLargo"/> y las demás).
    /// </summary>
    public static void Validar(string campo, string? contrasena, string? nombreAcceso, int longitudMinima, int longitudMaxima, List<DetalleError> errores)
    {
        ArgumentNullException.ThrowIfNull(errores);
        var longitud = contrasena?.Length ?? 0;
        if (longitud < longitudMinima || longitud > longitudMaxima)
        {
            // Con un largo inválido no se evalúan las demás: el mensaje útil es el del largo.
            errores.Add(new DetalleError(campo, ReglaLargo));
            return;
        }

        if (!string.IsNullOrWhiteSpace(nombreAcceso) && contrasena!.Contains(nombreAcceso.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            errores.Add(new DetalleError(campo, ReglaContieneUsuario));
        }

        if (EsComun(contrasena!))
        {
            errores.Add(new DetalleError(campo, ReglaComun));
        }
    }

    /// <summary>La contraseña está en la lista de comunes, sin distinguir mayúsculas.</summary>
    public static bool EsComun(string contrasena)
    {
        ArgumentNullException.ThrowIfNull(contrasena);
        return Comunes.Value.Contains(contrasena.ToLowerInvariant());
    }

    /// <summary>
    /// La contraseña es igual a la actual o a la anterior. Compara con la derivación guardada, nunca en claro: derivar la
    /// candidata con la sal de cada resumen. Un resumen nulo (no hay anterior) no coincide con nada.
    /// </summary>
    public static bool EsRepetida(string contrasena, string? resumenActual, string? resumenAnterior)
    {
        ArgumentNullException.ThrowIfNull(contrasena);
        return (resumenActual is not null && DerivacionDeContrasena.Verificar(contrasena, resumenActual))
            || (resumenAnterior is not null && DerivacionDeContrasena.Verificar(contrasena, resumenAnterior));
    }

    /// <summary>Texto para una persona de las reglas incumplidas.</summary>
    public static string Explicar(IEnumerable<DetalleError> detalle, int longitudMinima, int longitudMaxima)
    {
        ArgumentNullException.ThrowIfNull(detalle);
        var frases = detalle.Select(d => d.Mensaje switch
        {
            ReglaLargo => string.Create(CultureInfo.InvariantCulture, $"debe tener de {longitudMinima} a {longitudMaxima} caracteres"),
            ReglaContieneUsuario => "no puede contener el nombre de acceso",
            ReglaComun => "es una contraseña demasiado común",
            ReglaRepetida => "no puede ser igual a la actual ni a la anterior",
            _ => d.Mensaje,
        });
        return "La contraseña no cumple la política (DEC-085): " + string.Join("; ", frases) + ".";
    }

    private static HashSet<string> CargarComunes()
    {
        using var flujo = typeof(PoliticaDeContrasena).Assembly.GetManifestResourceStream(RecursoDeComunes)
            ?? throw new InvalidOperationException($"Falta el recurso {RecursoDeComunes}.");
        using var lector = new StreamReader(flujo);
        var conjunto = new HashSet<string>(StringComparer.Ordinal);
        while (lector.ReadLine() is { } linea)
        {
            var texto = linea.Trim();
            if (texto.Length > 0 && texto[0] != '#')
            {
                conjunto.Add(texto.ToLowerInvariant());
            }
        }

        return conjunto;
    }
}
