using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Cryptography.KeyDerivation;

namespace Plataforma.Core.Dominio;

/// <summary>
/// Derivación de contraseñas con PBKDF2-HMAC-SHA256 y sal propia por contraseña (BR-CORE-010, IT-005 P3). El texto guardado
/// lleva el algoritmo, las iteraciones y la sal, para poder subir las iteraciones después sin perder las contraseñas que ya
/// existen: <c>PBKDF2-SHA256$iteraciones$sal$derivación</c>, con la sal y la derivación en Base64. De ese texto no se
/// recupera la contraseña. La comparación es de tiempo constante.
/// </summary>
public static class DerivacionDeContrasena
{
    public const string Algoritmo = "PBKDF2-SHA256";

    public const int LongitudSal = 16;

    public const int LongitudDerivacion = 32;

    /// <summary>Tope de iteraciones que se acepta leer de un texto guardado; protege de un valor absurdo.</summary>
    public const int MaximoIteraciones = 10_000_000;

    private const char Separador = '$';

    /// <summary>Sal fija, solo para gastar el mismo tiempo cuando el usuario no existe. No protege ninguna contraseña real.</summary>
    private static readonly byte[] SalDeRelleno = new byte[LongitudSal];

    /// <summary>Deriva la contraseña con una sal nueva y devuelve el texto que se guarda.</summary>
    public static string Derivar(string contrasena, int iteraciones)
    {
        ArgumentNullException.ThrowIfNull(contrasena);
        ArgumentOutOfRangeException.ThrowIfLessThan(iteraciones, 1);
        var sal = RandomNumberGenerator.GetBytes(LongitudSal);
        var derivacion = Calcular(contrasena, sal, iteraciones, LongitudDerivacion);
        return string.Join(
            Separador,
            Algoritmo,
            iteraciones.ToString(CultureInfo.InvariantCulture),
            Convert.ToBase64String(sal),
            Convert.ToBase64String(derivacion));
    }

    /// <summary>
    /// Verifica una contraseña contra el texto guardado. Un texto con otra forma, otro algoritmo o iteraciones fuera de
    /// rango nunca coincide.
    /// </summary>
    public static bool Verificar(string contrasena, string? guardado)
    {
        ArgumentNullException.ThrowIfNull(contrasena);
        if (!TryLeer(guardado, out var iteraciones, out var sal, out var esperada))
        {
            return false;
        }

        var obtenida = Calcular(contrasena, sal, iteraciones, esperada.Length);
        return CryptographicOperations.FixedTimeEquals(obtenida, esperada);
    }

    /// <summary>
    /// Gasta lo mismo que una verificación real. Se usa cuando el usuario no existe, para que el tiempo de respuesta no
    /// revele qué usuarios existen (IT-005 P3, P5). Siempre es falso.
    /// </summary>
    public static bool VerificarContraNadie(string contrasena, int iteraciones)
    {
        ArgumentNullException.ThrowIfNull(contrasena);
        _ = Calcular(contrasena, SalDeRelleno, Math.Max(1, iteraciones), LongitudDerivacion);
        return false;
    }

    /// <summary>Iteraciones guardadas en el texto, o nulo si el texto no tiene la forma esperada.</summary>
    public static int? IteracionesGuardadas(string? guardado) =>
        TryLeer(guardado, out var iteraciones, out _, out _) ? iteraciones : null;

    private static byte[] Calcular(string contrasena, byte[] sal, int iteraciones, int longitud) =>
        KeyDerivation.Pbkdf2(contrasena, sal, KeyDerivationPrf.HMACSHA256, iteraciones, longitud);

    private static bool TryLeer(string? guardado, out int iteraciones, out byte[] sal, out byte[] derivacion)
    {
        iteraciones = 0;
        sal = [];
        derivacion = [];
        var campos = guardado?.Split(Separador);
        if (campos is not { Length: 4 } || campos[0] != Algoritmo)
        {
            return false;
        }

        if (!int.TryParse(campos[1], NumberStyles.None, CultureInfo.InvariantCulture, out iteraciones)
            || iteraciones < 1
            || iteraciones > MaximoIteraciones)
        {
            return false;
        }

        try
        {
            sal = Convert.FromBase64String(campos[2]);
            derivacion = Convert.FromBase64String(campos[3]);
        }
        catch (FormatException)
        {
            return false;
        }

        return sal.Length > 0 && derivacion.Length > 0;
    }
}
