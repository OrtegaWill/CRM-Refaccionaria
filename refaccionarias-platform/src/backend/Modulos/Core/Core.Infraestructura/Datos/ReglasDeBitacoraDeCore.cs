using Plataforma.Compartido.Datos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Infraestructura.Datos;

/// <summary>
/// Qué entidades de CORE registra la bitácora automática y con qué nombre de acción (SPEC-CORE-002 §11, punto 3 de IT-021): altas y
/// cambios de usuario, restablecimientos, bloqueos y desbloqueos, asignaciones, roles y sucursales. Nunca se escribe una contraseña ni
/// su resumen. Los contadores de intentos fallidos no son un hecho auditable por sí solos y quedan fuera.
/// </summary>
internal static class ReglasDeBitacoraDeCore
{
    public static InterceptorDeBitacora Interceptor { get; } = new(Crear());

    private static Dictionary<Type, ReglaDeBitacora> Crear() => new()
    {
        [typeof(Usuario)] = new(
            "usuario",
            Conjunto("ResumenContrasena", "ResumenContrasenaAnterior", "IntentosFallidos", "BloqueosDelDia", "DiaDeBloqueos"),
            AccionDeUsuario),
        [typeof(Sucursal)] = new("sucursal", Conjunto(), AccionDeSucursal),
        [typeof(Empresa)] = new("empresa", Conjunto()),
        [typeof(Organizacion)] = new("organizacion", Conjunto()),
        [typeof(Rol)] = new("rol", Conjunto()),
        [typeof(RolPermiso)] = new("rol", Conjunto("Id"), (_, _, _) => "permisos", e => (Guid)e.Property("RolId").CurrentValue!),
        [typeof(AsignacionRol)] = new(
            "asignacion",
            Conjunto(),
            (tipo, _, _) => tipo switch { TipoDeCambio.Alta => "asignar", TipoDeCambio.Baja => "quitar", _ => "cambio" }),
    };

    private static HashSet<string> Conjunto(params string[] nombres) => new(nombres, StringComparer.Ordinal);

    private static string AccionDeUsuario(TipoDeCambio tipo, IReadOnlyDictionary<string, object?> anteriores, IReadOnlyDictionary<string, object?> nuevos)
    {
        if (tipo != TipoDeCambio.Cambio)
        {
            return tipo == TipoDeCambio.Alta ? "alta" : "baja";
        }

        if (nuevos.TryGetValue("estado", out var estado))
        {
            return (estado as string, anteriores.GetValueOrDefault("estado") as string) switch
            {
                ("bloqueado", _) => "bloquear",
                ("desactivado", _) => "desactivar",
                ("activo", "bloqueado") => "desbloquear",
                ("activo", "desactivado") => "reactivar",
                _ => "cambio",
            };
        }

        if (nuevos.ContainsKey("contrasenaTemporalVenceEn") && nuevos.GetValueOrDefault("contrasenaTemporalVenceEn") is not null)
        {
            return "restablecer_contrasena";
        }

        if (nuevos.TryGetValue("debeCambiarContrasena", out var debe) && debe is false)
        {
            return "cambiar_contrasena";
        }

        return nuevos.ContainsKey("bloqueadoHasta") ? "bloqueo_temporal" : "cambio";
    }

    private static string AccionDeSucursal(TipoDeCambio tipo, IReadOnlyDictionary<string, object?> anteriores, IReadOnlyDictionary<string, object?> nuevos)
    {
        if (tipo == TipoDeCambio.Cambio && nuevos.TryGetValue("estado", out var estado))
        {
            return (estado as string) switch { "suspendida" => "suspender", "baja" => "baja", _ => "reactivar" };
        }

        return tipo == TipoDeCambio.Alta ? "alta" : "cambio";
    }
}
