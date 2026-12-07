using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Plataforma.Taller.Dominio;

/// <summary>
/// Los campos de la recepción que el negocio puede volver obligatorios por tipo de unidad (<c>tal_recepcion_campo</c>; SPEC-TAL-001 §6.1 puntos 3 y 4). Se guardan y viajan
/// como en la restricción de la tabla (<c>lectura_uso</c>); al leer se acepta también la forma camelCase.
/// </summary>
public static class CamposDeRecepcion
{
    public const string LecturaUso = "lectura_uso";
    public const string NivelCombustible = "nivel_combustible";
    public const string Condiciones = "condiciones";
    public const string Sintomas = "sintomas";
    public const string FechaPrometida = "fecha_prometida";
    public const string Pertenencias = "pertenencias";

    public static IReadOnlyList<string> Todos { get; } = [LecturaUso, NivelCombustible, Condiciones, Sintomas, FechaPrometida, Pertenencias];

    /// <summary>El campo en su forma guardada, o nulo si no es uno de los seis.</summary>
    public static string? Normalizar(string? campo)
    {
        if (campo is null)
        {
            return null;
        }

        var viene = campo.Trim();
        foreach (var c in Todos)
        {
            if (string.Equals(c, viene, StringComparison.Ordinal) || string.Equals(Camel(c), viene, StringComparison.Ordinal))
            {
                return c;
            }
        }

        return null;
    }

    /// <summary>El nombre del campo en el cuerpo de la petición, como lo reporta <c>detalle</c>.</summary>
    public static string RutaDeError(string campo) => campo switch
    {
        LecturaUso => "recepcion.lecturaUso",
        NivelCombustible => "recepcion.nivelCombustible",
        Condiciones => "recepcion.condiciones",
        Sintomas => "sintomas",
        FechaPrometida => "fechaPrometida",
        Pertenencias => "recepcion.pertenencias",
        _ => campo,
    };

    private static string Camel(string c) => string.Concat(c.Split('_').Select((p, i) => i == 0 ? p : char.ToUpperInvariant(p[0]) + p[1..]));
}

/// <summary>Los tres tipos de respuesta de un punto de la lista de verificación y los valores que admite cada uno.</summary>
public static class TiposDeRespuesta
{
    public const string SiNo = "si_no";
    public const string BienRegularMal = "bien_regular_mal";
    public const string Texto = "texto";
    public const int TextoMaximo = 500;

    public static string? Normalizar(string? tipo) => tipo?.Trim() switch
    {
        SiNo or "siNo" => SiNo,
        BienRegularMal or "bienRegularMal" => BienRegularMal,
        Texto => Texto,
        _ => null,
    };

    /// <summary>La respuesta es de las que admite el tipo: <c>si</c> y <c>no</c>; <c>bien</c>, <c>regular</c> y <c>mal</c>; o texto libre de hasta 500 caracteres.</summary>
    public static bool EsValida(string tipo, string respuesta) => tipo switch
    {
        SiNo => respuesta is "si" or "no",
        BienRegularMal => respuesta is "bien" or "regular" or "mal",
        Texto => respuesta.Length <= TextoMaximo,
        _ => false,
    };
}

public static class NivelesDeCombustible
{
    public static IReadOnlyList<string> Todos { get; } = ["vacio", "1/4", "1/2", "3/4", "lleno"];
}

public sealed record RespuestaGuardada(Guid PuntoId, int Numero, string Texto, string TipoRespuesta, bool Obligatorio, string? Respuesta, string? Nota);

public sealed record PertenenciaGuardada(int Numero, string Clase, string Descripcion, bool Retirada);

/// <summary>Lo que fija la huella de la recepción: lo que el cliente ve y firma.</summary>
public sealed record ContenidoDeRecepcion(
    string MotivoIngreso, string? Sintomas, decimal? LecturaUso, string MedidaUso, string? LecturaMenorNota, string? NivelCombustible, string? Condiciones, string? Observaciones, Guid? ListaId,
    IReadOnlyList<RespuestaGuardada> Respuestas, IReadOnlyList<PertenenciaGuardada> Pertenencias);

/// <summary>
/// SHA-256 del contenido en forma canónica (SPEC-TAL-001 §6.1, «Aceptación»; CP-TAL-51): cada dato en su renglón, en orden fijo, con los números sin ceros de relleno y las
/// listas por número. Si la recepción cambia mientras el cliente firma, la huella que él vio ya no coincide. Quedan fuera la versión y las fechas: no son lo que se firma.
/// </summary>
public static class HuellaDeRecepcion
{
    public static string Calcular(ContenidoDeRecepcion c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var t = new StringBuilder();
        void L(string clave, string? valor) => t.Append(clave).Append('=').Append(valor is null ? "~" : valor.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal)).Append('\n');
        L("motivo", c.MotivoIngreso);
        L("sintomas", c.Sintomas);
        L("lectura", c.LecturaUso?.ToString("0.####", CultureInfo.InvariantCulture));
        L("medida", c.MedidaUso);
        L("lecturaMenorNota", c.LecturaMenorNota);
        L("combustible", c.NivelCombustible);
        L("condiciones", c.Condiciones);
        L("observaciones", c.Observaciones);
        L("lista", c.ListaId?.ToString("D"));
        foreach (var r in c.Respuestas.OrderBy(r => r.Numero).ThenBy(r => r.PuntoId))
        {
            L("respuesta", string.Join('|', r.PuntoId.ToString("D"), r.Numero.ToString(CultureInfo.InvariantCulture), r.Texto, r.TipoRespuesta, r.Obligatorio ? "1" : "0", r.Respuesta ?? "~", r.Nota ?? "~"));
        }

        foreach (var p in c.Pertenencias.OrderBy(p => p.Numero))
        {
            L("pertenencia", string.Join('|', p.Numero.ToString(CultureInfo.InvariantCulture), p.Clase, p.Descripcion, p.Retirada ? "1" : "0"));
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(t.ToString())));
    }
}
