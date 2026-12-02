using Plataforma.Compartido.Datos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Infraestructura.Datos;

/// <summary>
/// Bitácora automática de las PC (SPEC-CORE-002 §11; IT-021 punto 3): alta, activación, suspensión, reactivación y revocación. La clave
/// pública y la actividad no se registran: la primera es larga y no cambia el hecho, la segunda cambia cada cinco minutos.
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

        return nuevos.TryGetValue("estado", out var estado)
            ? (estado as string, anteriores.GetValueOrDefault("estado") as string) switch
            {
                ("activa", "pendiente") => "activar",
                ("activa", _) => "reactivar",
                ("suspendida", _) => "suspender",
                ("revocada", _) => "revocar",
                _ => "cambio",
            }
            : "cambio";
    }
}
