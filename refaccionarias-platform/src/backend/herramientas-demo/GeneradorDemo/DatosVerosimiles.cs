using System.Globalization;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// IT-720 (DEC-291, tarea 6 de IT-718): RFC y teléfonos inventados que parecen reales pero no pueden existir. Todo es determinista con la semilla (R8) y
/// único por <c>(n, semilla)</c> mientras <c>n</c> sea menor que el espacio de cada generador (1296 para el RFC, 810 000 para el teléfono).
/// <list type="bullet">
/// <item>RFC: estructura del SAT (siglas, fecha AAMMDD válida y homoclave de 3). El último carácter se calcula con el algoritmo de módulo 11 y después se
/// cambia por otro: ningún RFC generado tiene dígito verificador válido, así que ninguno puede pertenecer a un contribuyente.</item>
/// <item>Teléfono: 10 dígitos, LADA real de una lista corta y número local de 7 dígitos que empieza en 0 (no se asigna a ningún abonado).</item>
/// </list>
/// </summary>
public static class DatosVerosimiles
{
    private const string Alfabeto = "0123456789ABCDEFGHIJKLMN&OPQRSTUVWXYZ*Ñ";
    private const string Letras = "ABCDEFGHIJKLMNOPQRSTUVWYZ";
    private const string Homoclave = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const int EspacioDeRfc = 36 * 36;
    private const int EspacioDeTelefono = 9 * 100 * 9 * 100;

    /// <summary>LADAs de tres dígitos de ciudades grandes (Puebla, Querétaro, Aguascalientes, León, Chihuahua, Juárez, Hermosillo, Tijuana, Mérida, Toluca, Tampico, Torreón, Oaxaca, Tuxtla).</summary>
    private static readonly string[] Ladas = ["222", "442", "449", "477", "614", "656", "662", "664", "999", "722", "833", "871", "951", "961"];

    /// <summary>RFC de persona moral (12) o física (13) número <paramref name="n"/> de la semilla; el dígito verificador es siempre incorrecto.</summary>
    public static string Rfc(bool moral, int n, int semilla)
    {
        var h = Mezcla(n, semilla, moral);
        var siglas = new char[moral ? 3 : 4];
        for (var i = 0; i < siglas.Length; i++)
        {
            siglas[i] = Letras[(int)((h >> (i * 8)) % (ulong)Letras.Length)];
        }

        // Fecha válida: día 1 a 28, que existe en todos los meses.
        var anio = moral ? 1985 + (int)((h >> 32) % 30) : 1950 + (int)((h >> 32) % 50);
        var mes = 1 + (int)((h >> 40) % 12);
        var dia = 1 + (int)((h >> 44) % 28);
        var fecha = new DateOnly(anio, mes, dia).ToString("yyMMdd", CultureInfo.InvariantCulture);

        // La homoclave (2 caracteres) codifica una permutación de n: dos n distintos nunca dan el mismo RFC.
        var k = (int)(((long)n * 7919 + ((long)semilla * 104_729)) % EspacioDeRfc);
        var homoclave = string.Concat(Homoclave[k / 36], Homoclave[k % 36]);
        var sinDigito = string.Concat(new string(siglas), fecha, homoclave);
        var correcto = DigitoVerificador(sinDigito);
        var incorrecto = Homoclave[(Homoclave.IndexOf(correcto, StringComparison.Ordinal) + 1 + (int)((h >> 52) % 9)) % Homoclave.Length];
        return sinDigito + incorrecto;
    }

    /// <summary>El dígito verificador que el SAT calcularía (módulo 11) para los primeros 11 o 12 caracteres de un RFC.</summary>
    public static char DigitoVerificador(string sinDigito)
    {
        ArgumentNullException.ThrowIfNull(sinDigito);
        var texto = sinDigito.Length == 11 ? " " + sinDigito : sinDigito;
        var suma = 0;
        for (var i = 0; i < 12; i++)
        {
            var c = texto[i] == ' ' ? 37 : Alfabeto.IndexOf(texto[i], StringComparison.Ordinal);
            suma += (c < 0 ? 0 : c) * (13 - i);
        }

        var digito = 11 - (suma % 11);
        return digito switch { 11 => '0', 10 => 'A', _ => (char)('0' + digito) };
    }

    public const string RfcGenerico = "XAXX010101000";

    /// <summary>
    /// RC-16 (IT-720): cuántos RFC delatan un dato de prueba: el genérico o uno con dígito verificador válido. Los <paramref name="delSat"/> (receptores de
    /// prueba del SAT, RC-18) no cuentan; el público en general ya viene excluido por quien consulta.
    /// </summary>
    public static int CuantosDelatan(IEnumerable<string> rfcs, ISet<string> delSat)
    {
        ArgumentNullException.ThrowIfNull(rfcs);
        ArgumentNullException.ThrowIfNull(delSat);
        return rfcs.Count(r => !delSat.Contains(r) && (r == RfcGenerico || TieneDigitoValido(r)));
    }

    /// <summary>¿Tiene estructura de RFC (12 o 13 caracteres, fecha válida) y su último carácter coincide con el calculado?</summary>
    public static bool TieneDigitoValido(string rfc)
    {
        ArgumentNullException.ThrowIfNull(rfc);
        return EsEstructuraValida(rfc) && DigitoVerificador(rfc[..^1]) == rfc[^1];
    }

    /// <summary>Siglas de letras (3 o 4, con &amp; y Ñ permitidas), fecha AAMMDD real y homoclave alfanumérica de 3.</summary>
    public static bool EsEstructuraValida(string rfc)
    {
        ArgumentNullException.ThrowIfNull(rfc);
        if (rfc.Length is not (12 or 13))
        {
            return false;
        }

        var n = rfc.Length - 9;
        return rfc[..n].All(c => c is >= 'A' and <= 'Z' or '&' or 'Ñ')
            && rfc[^3..].All(c => c is >= '0' and <= '9' or >= 'A' and <= 'Z')
            && DateOnly.TryParseExact(rfc.Substring(n, 6), "yyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    /// <summary>Teléfono de 10 dígitos número <paramref name="n"/>: LADA real y local de 7 dígitos que empieza en 0, sin más de dos ceros seguidos.</summary>
    public static string Telefono(int n, int semilla)
    {
        var k = (int)(((long)n * 7919 + ((long)semilla * 104_729)) % EspacioDeTelefono);
        var a = (k % 9) + 1;
        k /= 9;
        var bc = k % 100;
        k /= 100;
        var d = (k % 9) + 1;
        var ef = k / 9;
        var lada = Ladas[(int)(((long)n * 31 + semilla) % Ladas.Length)];
        return string.Create(CultureInfo.InvariantCulture, $"{lada}0{a}{bc:D2}{d}{ef:D2}");
    }

    private static ulong Mezcla(int n, int semilla, bool moral)
    {
        var x = ((ulong)(uint)n << 32) ^ (uint)semilla ^ (moral ? 0x9E3779B97F4A7C15UL : 0x517CC1B727220A95UL);
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }
}
