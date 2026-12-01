namespace Plataforma.Core.Aplicacion;

/// <summary>Los dos tokens que recibe la terminal, con su vencimiento. Se entregan una sola vez: en la base solo queda su resumen.</summary>
public sealed record TokensDeSesion(
    string TokenAcceso, DateTimeOffset AccesoVenceEn, string TokenRenovacion, DateTimeOffset RenovacionVenceEn);

/// <summary>Lo que recibe la terminal al abrir sesión.</summary>
public sealed record SesionIniciada(
    Guid SesionId, Guid UsuarioId, Guid SucursalId, bool DebeCambiarContrasena, TokensDeSesion Tokens);

/// <summary>
/// Por qué se rechazó un inicio de sesión, tal como se le dice al cliente (IT-005 P5). Solo hay dos respuestas posibles:
/// la del dispositivo, que es 403 (PS-03), y todo lo demás, que responde lo mismo.
/// </summary>
public enum RechazoDeInicio
{
    Ninguno,
    Dispositivo,
    Credenciales,
}

/// <summary>
/// Resultado de un inicio de sesión. Un rechazo no es un fallo de la operación: el intento se registra y el contador de
/// fallos se guarda, así que la transacción se confirma.
/// </summary>
public sealed record ResultadoDeInicio(SesionIniciada? Sesion, RechazoDeInicio Rechazo, string? MotivoDeDispositivo = null)
{
    public static ResultadoDeInicio Aceptado(SesionIniciada sesion) => new(sesion, RechazoDeInicio.Ninguno);

    public static ResultadoDeInicio Rechazado(RechazoDeInicio rechazo, string? motivoDeDispositivo = null) => new(null, rechazo, motivoDeDispositivo);
}

public enum RechazoDeRenovacion
{
    Ninguno,

    /// <summary>La terminal no se reconoce: 403 (PS-03).</summary>
    Dispositivo,

    /// <summary>El token no sirve, o se cerró la sesión por reutilizarlo o usarlo desde otra terminal: 401.</summary>
    Sesion,
}

public sealed record ResultadoDeRenovacion(TokensDeSesion? Tokens, RechazoDeRenovacion Rechazo, string? MotivoDeDispositivo = null)
{
    public static ResultadoDeRenovacion Renovado(TokensDeSesion tokens) => new(tokens, RechazoDeRenovacion.Ninguno);

    public static ResultadoDeRenovacion Rechazado(RechazoDeRenovacion rechazo, string? motivoDeDispositivo = null) => new(null, rechazo, motivoDeDispositivo);
}

public enum ResultadoDeCambioDeContrasena
{
    Cambiada,

    /// <summary>La contraseña actual no coincide. Cuenta como un fallo de acceso.</summary>
    ContrasenaActualIncorrecta,

    /// <summary>La cuenta está bloqueada de forma temporal y no admite el cambio.</summary>
    BloqueoTemporal,
}
