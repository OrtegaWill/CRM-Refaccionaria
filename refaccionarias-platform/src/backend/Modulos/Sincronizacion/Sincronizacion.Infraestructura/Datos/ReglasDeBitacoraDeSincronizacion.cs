using Plataforma.Compartido.Datos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Infraestructura.Datos;

/// <summary>
/// Bitácora automática de las PC (SPEC-CORE-002 §11; IT-021 punto 3): alta, activación, suspensión, reactivación, revocación y
/// «autorizar de nuevo» (ADR-018: la huella anterior queda en la bitácora). La clave pública y la actividad no se registran: la primera es
/// larga y no cambia el hecho, la segunda cambia cada cinco minutos. La huella y la protección sí: no son secretos.
/// </summary>
internal static class ReglasDeBitacoraDeSincronizacion
{
    public static InterceptorDeBitacora Interceptor { get; } = new(new Dictionary<Type, ReglaDeBitacora>
    {
        [typeof(Dispositivo)] = new(
            "pc",
            new HashSet<string>(["ClavePublica", "UltimaActividadEn"], StringComparer.Ordinal),
            AccionDeEstado),
    });

    private static string AccionDeEstado(TipoDeCambio tipo, IReadOnlyDictionary<string, object?> anteriores, IReadOnlyDictionary<string, object?> nuevos)
    {
        if (tipo != TipoDeCambio.Cambio)
        {
            return tipo == TipoDeCambio.Alta ? "alta" : "baja";
        }

        // Cambia la huella (activa → activa) o la PC vuelve de revocada (solo «autorizar de nuevo» lo hace): no es una reactivación.
        if (nuevos.ContainsKey("huella") && !(nuevos.GetValueOrDefault("estado") as string == "activa" && anteriores.GetValueOrDefault("estado") as string == "pendiente"))
        {
            return "autorizar_de_nuevo";
        }

        return nuevos.TryGetValue("estado", out var estado)
            ? (estado as string, anteriores.GetValueOrDefault("estado") as string) switch
            {
                ("activa", "pendiente") => "activar",
                ("activa", "revocada") => "autorizar_de_nuevo",
                ("activa", _) => "reactivar",
                ("suspendida", _) => "suspender",
                ("revocada", _) => "revocar",
                _ => "cambio",
            }
            : "cambio";
    }
}
