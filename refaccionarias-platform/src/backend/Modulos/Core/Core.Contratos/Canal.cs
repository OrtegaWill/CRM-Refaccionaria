using Plataforma.Compartido;

namespace Plataforma.Core.Contratos;

/// <summary>
/// Valida el token de acceso de una petición y, si es válido, llena el contexto de la operación (SPEC-CORE-001 §6, punto 2).
/// Lo usa el canal de peticiones del anfitrión.
/// </summary>
public interface IValidadorDeSesion
{
    Task<Resultado<SesionActual>> ValidarAsync(string? tokenAcceso, CancellationToken cancelacion);
}

/// <summary>
/// Paso «módulo habilitado» del canal (arquitectura-core §3, paso 5). SPEC-CORE-002 (IT-021) lo resuelve con el estado de cada
/// módulo por empresa; un módulo sin estado explícito está habilitado.
/// </summary>
public interface IModulosHabilitados
{
    Task<bool> EstaHabilitadoAsync(string codigoModulo, SesionActual sesion, CancellationToken cancelacion);
}

/// <summary>Errores que el canal de peticiones responde por sí mismo. El código es estable y trazable.</summary>
public static class ErroresDeCanal
{
    public const string CodigoDispositivoNoAutorizado = "core.sesion.dispositivo_no_autorizado";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";
    public const string CodigoModuloDeshabilitado = "core.modulo.deshabilitado";
    public const string CodigoDebeCambiarContrasena = "core.sesion.debe_cambiar_contrasena";
    public const string CodigoRutaNoExiste = "core.ruta.no_existe";
    public const string CodigoMetodoNoPermitido = "core.ruta.metodo_no_permitido";

    /// <summary>El tipo de la PC no admite el módulo de la ruta (BR-SYN-003, SC-011). Lo emite el canal; el código es de SYN, dueño de la regla.</summary>
    public const string CodigoModuloNoAdmitido = "syn.dispositivo.modulo_no_admitido";

    public static ErrorRegla DispositivoNoAutorizado() =>
        new(CodigoDispositivoNoAutorizado, "La terminal no está autorizada para operar en esta sucursal (ADR-010).");

    /// <summary>No nombra el permiso que falta: quien pregunta no necesita saber cómo se llama.</summary>
    public static ErrorRegla PermisoDenegado() =>
        new(CodigoPermisoDenegado, "No tiene permiso para esta operación en esta sucursal (SPEC-CORE-001 §6, punto 3).");

    public static ErrorRegla ModuloDeshabilitado() =>
        new(CodigoModuloDeshabilitado, "El módulo no está habilitado para esta sucursal (arquitectura-core §3).");

    /// <summary>No dice qué módulos sí admite el tipo: quien pregunta no necesita ese dato.</summary>
    public static ErrorRegla ModuloNoAdmitido() =>
        new(CodigoModuloNoAdmitido, "Este tipo de PC no puede usar este módulo (BR-SYN-003).");

    public static ErrorRegla DebeCambiarContrasena() =>
        new(CodigoDebeCambiarContrasena, "Debe cambiar su contraseña antes de seguir (FR-CORE-005).");

    public static ErrorRegla RutaNoExiste() => new(CodigoRutaNoExiste, "La ruta no existe.");

    public static ErrorRegla MetodoNoPermitido() => new(CodigoMetodoNoPermitido, "La ruta no admite ese método.");
}
