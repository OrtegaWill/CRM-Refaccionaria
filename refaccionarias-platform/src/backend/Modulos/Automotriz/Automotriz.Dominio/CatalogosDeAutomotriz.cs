namespace Plataforma.Automotriz.Dominio;

/// <summary>
/// Valores de catálogo que fija el expediente como arranque (SPEC-AUT-001 §5.1 y DEC-130, punto 4). La lista definitiva del negocio es pendiente y
/// puede crecer (ejes de vehículo pesado, DP-08): agregar un valor es agregarlo aquí, no cambiar el esquema.
/// </summary>
public static class CatalogosDeAutomotriz
{
    public static readonly IReadOnlyList<string> Posiciones = ["delantera", "trasera", "noAplica"];

    public static readonly IReadOnlyList<string> Lados = ["izquierdo", "derecho", "ambos", "noAplica"];

    public static readonly IReadOnlyList<string> TiposDeOpcion = ["original", "equivalente", "generica"];

    public const string TipoEquivalente = "equivalente";

    public const string TipoSustitucion = "sustitucion";

    public const string DireccionBidireccional = "bidireccional";

    public const string DireccionOrigenADestino = "origenADestino";

    public const string Vigente = "vigente";

    public const string Retirada = "retirada";

    public const string OrigenPlataforma = "plataforma";

    public const string OrigenEmpresa = "empresa";

    public static bool EsPosicion(string? valor) => valor is not null && Posiciones.Contains(valor);

    public static bool EsLado(string? valor) => valor is not null && Lados.Contains(valor);

    public static bool EsTipoDeOpcion(string? valor) => valor is not null && TiposDeOpcion.Contains(valor);
}

/// <summary>Cómo se guardan el número de serie y la placa de una unidad: mayúsculas y sin espacios (FR-AUT-011). El formato de 17 caracteres solo avisa (DEC-123).</summary>
public static class IdentificadoresDeVehiculo
{
    public static string? Limpiar(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var sinEspacios = new string([.. valor.Where(c => !char.IsWhiteSpace(c))]);
        return sinEspacios.ToUpperInvariant();
    }

    /// <summary>17 caracteres alfanuméricos sin I, O ni Q (el formato de un VIN). Solo se anota; no se decodifica.</summary>
    public static bool TieneFormatoEstandar(string serie) =>
        serie.Length == 17 && serie.All(c => c is (>= '0' and <= '9') or (>= 'A' and <= 'Z' and not 'I' and not 'O' and not 'Q'));
}
