namespace Plataforma.Taller.Dominio;

/// <summary>Una prueba del control de calidad, ya limpia (sin espacios en los extremos y con el resultado como se guarda).</summary>
public sealed record PruebaDeCalidad(string Descripcion, string Resultado, string? Medicion, string? Nota);

/// <summary>
/// Reglas puras del control de calidad (SPEC-TAL-004 §6.1 punto 4; BR-TAL-018; IT-536, OC-17). En la base los enumerados van en snake_case y en la API en camelCase (<c>noPasa</c>,
/// <c>noAplica</c>). Calidad con «pasa» no cambia el estado de la orden; «no pasa» la regresa a <c>en_proceso</c> (fila 13).
/// </summary>
public static class Calidad
{
    public const string Pasa = "pasa";
    public const string NoPasa = "no_pasa";

    public const string Correcta = "correcta";
    public const string Incorrecta = "incorrecta";
    public const string NoAplica = "no_aplica";

    public const int DescripcionMaxima = 300;
    public const int MedicionMaxima = 100;
    public const int NotaMaxima = 500;
    public const int MotivoMaximo = 300;
    public const int ObservacionesMaximas = 4000;
    public const int PruebasMaximas = 100;
    public const int RetrabajosMaximos = 50;

    /// <summary>El resultado como se guarda; nulo si no es <c>pasa</c> ni <c>noPasa</c>.</summary>
    public static string? Resultado(string? api) => api switch { "pasa" => Pasa, "noPasa" => NoPasa, _ => null };

    public static string ResultadoApi(string guardado) => guardado == NoPasa ? "noPasa" : guardado;

    /// <summary>El resultado de una prueba como se guarda; nulo si no es <c>correcta</c>, <c>incorrecta</c> ni <c>noAplica</c>.</summary>
    public static string? ResultadoDePrueba(string? api) => api switch { "correcta" => Correcta, "incorrecta" => Incorrecta, "noAplica" => NoAplica, _ => null };

    public static string ResultadoDePruebaApi(string guardado) => guardado == NoAplica ? "noAplica" : guardado;

    /// <summary>Se revisa solo con la orden en control de calidad.</summary>
    public static bool AdmiteRevisar(string estadoDeOrden) => estadoDeOrden == EstadosDeOrden.EnControlCalidad;

    /// <summary>Con un <c>pasa</c> ya dado en la última ronda, otra ronda solo admite <c>noPasa</c>.</summary>
    public static bool AdmiteRonda(string? resultadoDeLaUltima, string nuevo) => resultadoDeLaUltima != Pasa || nuevo == NoPasa;

    /// <summary><c>pasa</c> no admite una prueba <c>incorrecta</c>.</summary>
    public static bool PruebasPermitenPasar(string resultado, IEnumerable<PruebaDeCalidad> pruebas) => resultado != Pasa || pruebas.All(p => p.Resultado != Incorrecta);

    /// <summary>Un punto de lista contestado «no» o «mal» no impide pasar, pero exige nota.</summary>
    public static bool ExigeNota(string? respuesta) => respuesta is "no" or "mal";
}
