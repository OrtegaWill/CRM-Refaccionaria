namespace Plataforma.Core.Contratos;

/// <summary>
/// Lo que mide la sucursal al recibir una versión (enmienda de la política de precios E7, DEC-284 N3; IT-704): la proporción de precios que cambian
/// como FRACCIÓN de 0 a 1 (no porcentaje), cuántos cambian y cuántos se compararon.
/// </summary>
public sealed record CambioDePreciosDeVersion(decimal Proporcion, int PreciosQueCambian, int PreciosComparados);

/// <summary>
/// Mide, en la sucursal y con los datos que ya tiene, cuánto cambia un bloque recibido frente al de la versión ACTIVA (E7). No confía en nada que mande
/// el central: el bloque recibido ya pasó la firma y la validación. Solo lee. Lo implementa el módulo dueño del bloque (CAT para los precios).
/// </summary>
public interface IEvaluadorDeCambioDeVersion
{
    /// <summary>El ámbito de versión del bloque que sabe medir.</summary>
    string Ambito { get; }

    /// <summary>
    /// Compara el bloque recibido con el de la versión activa (nulo si la activa no traía esa sección). Devuelve nulo si el bloque no es suyo.
    /// </summary>
    Task<CambioDePreciosDeVersion?> ProporcionAsync(BloqueDeVersion? activo, BloqueDeVersion recibido, CancellationToken cancelacion);
}

/// <summary>Parámetros de la sucursal que gobiernan las versiones. No viajan en la versión: CORE rechaza la versión que los trae.</summary>
public static class ParametrosDeVersion
{
    /// <summary>Umbral, en porcentaje (0 a 100), de precios que cambian por encima del cual la versión espera confirmación. Solo de nivel sucursal.</summary>
    public const string ConfirmarSiCambianPct = "syn.version.confirmar_si_cambian_pct";
}
