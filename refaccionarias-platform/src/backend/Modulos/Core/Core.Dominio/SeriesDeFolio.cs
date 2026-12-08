using System.Security.Cryptography;
using System.Text;

namespace Plataforma.Core.Dominio;

/// <summary>
/// Las series de folio que toda sucursal necesita desde su primera configuración y la regla de su prefijo (DEC-143, punto 1): código de la sucursal,
/// letra del documento y guion (<c>S1V-000001</c>). Las claves son las de los contratos de cada módulo; CORE solo las conoce como texto.
/// </summary>
public static class SeriesDeFolio
{
    public const int LongitudMaximaDelPrefijo = 10;

    /// <summary>Un código de sucursal nuevo mide esto como máximo: con la letra y el guion, el prefijo cabe en <see cref="LongitudMaximaDelPrefijo"/>.</summary>
    public const int LongitudMaximaDelCodigoDeSucursal = 7;

    public const int LongitudPorOmision = 6;

    /// <summary>Tipo de documento y letra del prefijo. Las letras no se repiten. F, G y H: DEC-184.</summary>
    public static IReadOnlyList<(string Tipo, char Letra)> Catalogo { get; } =
    [
        ("ven.documento", 'V'),
        ("ven.cotizacion", 'C'),
        ("ven.devolucion", 'D'),
        ("ven.anticipo", 'B'),
        ("pos.corte", 'K'),
        ("com.compra", 'O'),
        ("com.recepcion", 'R'),
        ("com.devolucion", 'E'),
        ("com.requisicion", 'Q'),
        ("com.orden", 'P'),
        ("fin.abono", 'A'),
        ("fin.pago_proveedor", 'L'),
        ("inv.conteo", 'N'),
        ("inv.ajuste", 'J'),
        ("inv.traspaso", 'T'),
        ("inv.solicitud_red", 'M'),
        ("fis.ingreso", 'F'),
        ("fis.global", 'G'),
        ("fis.egreso", 'H'),
        ("tal.orden", 'S'),
    ];

    /// <summary>Las series internas de INV y la de <c>tal.orden</c> (T4), que <c>IFolios</c> crea sola si falta (un documento interno no espera a que alguien configure la sucursal).</summary>
    public static bool SeCreaSola(string tipo) => (tipo.StartsWith("inv.", StringComparison.Ordinal) || tipo == "tal.orden") && Catalogo.Any(c => c.Tipo == tipo);

    public static char? LetraDe(string tipo) => Catalogo.Where(c => c.Tipo == tipo).Select(c => (char?)c.Letra).FirstOrDefault();

    /// <summary>
    /// El prefijo del documento. Con un código de hasta 7 letras y números es <c>CÓDIGO + letra + «-»</c>. Un código más largo (de una instalación anterior a esta regla) o que
    /// choca con otro prefijo de la empresa se compacta: sus primeros 5 caracteres y 2 más derivados del código, y del <paramref name="intento"/> si hace falta otro.
    /// </summary>
    public static string Prefijo(string codigoDeSucursal, char letra, int intento = 0)
    {
        var limpio = new string([.. (codigoDeSucursal ?? string.Empty).Where(char.IsAsciiLetterOrDigit)]).ToUpperInvariant();
        if (limpio.Length == 0)
        {
            limpio = "X";
        }

        if (intento == 0 && limpio.Length <= LongitudMaximaDelCodigoDeSucursal)
        {
            return limpio + letra + "-";
        }

        var resumen = SHA256.HashData(Encoding.UTF8.GetBytes(limpio + "|" + intento.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        const string Alfabeto = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        var sufijo = new string([Alfabeto[resumen[0] % Alfabeto.Length], Alfabeto[resumen[1] % Alfabeto.Length]]);
        return limpio[..Math.Min(5, limpio.Length)] + sufijo + letra + "-";
    }

    /// <summary>Un prefijo vale si no está vacío, cabe, y no termina en dígito (con el número que sigue se leería como otro folio).</summary>
    public static string? MotivoDeRechazo(string? prefijo)
    {
        var p = prefijo?.Trim() ?? string.Empty;
        if (p.Length == 0)
        {
            return "No puede quedar vacío.";
        }

        if (p.Length > LongitudMaximaDelPrefijo)
        {
            return $"Máximo {LongitudMaximaDelPrefijo} caracteres.";
        }

        return char.IsAsciiDigit(p[^1]) ? "No puede terminar en un dígito: el folio se leería como otro número." : null;
    }
}
