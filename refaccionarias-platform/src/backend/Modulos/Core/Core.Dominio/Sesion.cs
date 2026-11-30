namespace Plataforma.Core.Dominio;

public enum EstadoDeSesion
{
    Activa,
    Cerrada,

    /// <summary>Un intento de acceso que no abrió sesión. Queda como historial (FR-CORE-006).</summary>
    Rechazada,
}

/// <summary>
/// Motivos reales de un rechazo o de un cierre. Se guardan en <c>core_sesion</c>; hacia afuera todo rechazo de credenciales
/// responde lo mismo (IT-005 P5), así que estos textos nunca viajan en una respuesta.
/// </summary>
public static class MotivosDeSesion
{
    public const string DispositivoAusente = "dispositivo_ausente";
    public const string DispositivoDesconocido = "dispositivo_desconocido";
    public const string DispositivoNoActivo = "dispositivo_no_activo";
    public const string DispositivoSinSucursal = "dispositivo_sin_sucursal";
    public const string Credenciales = "credenciales";
    public const string UsuarioBloqueado = "usuario_bloqueado";
    public const string UsuarioDesactivado = "usuario_desactivado";
    public const string BloqueoTemporal = "bloqueo_temporal";
    public const string SinAsignacion = "sin_asignacion";
    public const string SucursalNoActiva = "sucursal_no_activa";

    public const string CierreDelUsuario = "cierre_del_usuario";
    public const string RenovacionReutilizada = "renovacion_reutilizada";
    public const string OtroDispositivo = "otro_dispositivo";
    public const string RenovacionVencida = "renovacion_vencida";
    public const string UsuarioNoActivo = "usuario_no_activo";
    public const string ContrasenaCambiada = "contrasena_cambiada";
}

/// <summary>
/// Una sesión abierta, una cerrada o un intento de acceso rechazado (FR-CORE-006). Guarda solo el resumen de sus tokens
/// (IT-005 P2); al cerrarse o rechazarse no conserva ninguno.
/// </summary>
public sealed class Sesion : EntidadDeCore
{
    private Sesion()
    {
    }

    public Guid? UsuarioId { get; private set; }

    public Guid? SucursalId { get; private set; }

    public EstadoDeSesion Estado { get; private set; }

    public string? Motivo { get; private set; }

    public byte[]? TokenAccesoResumen { get; private set; }

    public byte[]? TokenRenovacionResumen { get; private set; }

    /// <summary>El resumen del token de renovación anterior a la última rotación: usarlo es una reutilización (PS-07).</summary>
    public byte[]? TokenRenovacionAnteriorResumen { get; private set; }

    public DateTimeOffset? AccesoVenceEn { get; private set; }

    public DateTimeOffset? RenovacionVenceEn { get; private set; }

    public DateTimeOffset? CerradaEn { get; private set; }

    public static Sesion Abrir(
        Guid id,
        Guid usuarioId,
        Guid sucursalId,
        Guid dispositivoId,
        byte[] accesoResumen,
        byte[] renovacionResumen,
        TimeSpan vidaAcceso,
        TimeSpan vidaRenovacion,
        DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(accesoResumen);
        ArgumentNullException.ThrowIfNull(renovacionResumen);
        var sesion = new Sesion
        {
            UsuarioId = usuarioId,
            SucursalId = sucursalId,
            Estado = EstadoDeSesion.Activa,
            TokenAccesoResumen = accesoResumen,
            TokenRenovacionResumen = renovacionResumen,
            AccesoVenceEn = ahora + vidaAcceso,
            RenovacionVenceEn = ahora + vidaRenovacion,
        };
        sesion.MarcarCreada(id, ahora, new OrigenDelCambio(usuarioId, dispositivoId));
        return sesion;
    }

    /// <summary>
    /// Registra un intento que no abrió sesión, con el motivo real. El usuario y la sucursal pueden no conocerse. Nadie se
    /// autenticó, así que no hay autor del registro.
    /// </summary>
    public static Sesion Rechazar(
        Guid id, string motivo, Guid? usuarioId, Guid? sucursalId, Guid? dispositivoId, DateTimeOffset ahora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        var sesion = new Sesion { UsuarioId = usuarioId, SucursalId = sucursalId, Estado = EstadoDeSesion.Rechazada, Motivo = motivo };
        sesion.MarcarCreada(id, ahora, new OrigenDelCambio(null, dispositivoId));
        return sesion;
    }

    public bool AccesoVigente(DateTimeOffset ahora) =>
        Estado == EstadoDeSesion.Activa && AccesoVenceEn is { } vence && vence > ahora;

    public bool RenovacionVigente(DateTimeOffset ahora) =>
        Estado == EstadoDeSesion.Activa && RenovacionVenceEn is { } vence && vence > ahora;

    /// <summary>
    /// Cambia los dos tokens. El de renovación vigente pasa a ser el anterior, que desde ese momento solo sirve para
    /// detectar su reutilización.
    /// </summary>
    public void Renovar(
        byte[] accesoResumen, byte[] renovacionResumen, TimeSpan vidaAcceso, TimeSpan vidaRenovacion, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        ArgumentNullException.ThrowIfNull(accesoResumen);
        ArgumentNullException.ThrowIfNull(renovacionResumen);
        if (Estado != EstadoDeSesion.Activa)
        {
            throw new InvalidOperationException("Solo una sesión activa se renueva.");
        }

        TokenRenovacionAnteriorResumen = TokenRenovacionResumen;
        TokenAccesoResumen = accesoResumen;
        TokenRenovacionResumen = renovacionResumen;
        AccesoVenceEn = ahora + vidaAcceso;
        RenovacionVenceEn = ahora + vidaRenovacion;
        MarcarCambiada(ahora, origen);
    }

    /// <summary>Cierra la sesión y descarta todos sus resúmenes. Cerrar una sesión que ya no está activa no hace nada.</summary>
    public void Cerrar(string motivo, DateTimeOffset ahora, OrigenDelCambio origen)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(motivo);
        if (Estado != EstadoDeSesion.Activa)
        {
            return;
        }

        Estado = EstadoDeSesion.Cerrada;
        Motivo = motivo;
        CerradaEn = ahora;
        TokenAccesoResumen = null;
        TokenRenovacionResumen = null;
        TokenRenovacionAnteriorResumen = null;
        AccesoVenceEn = null;
        RenovacionVenceEn = null;
        MarcarCambiada(ahora, origen);
    }

    public static string NombreDeEstado(EstadoDeSesion estado) => estado switch
    {
        EstadoDeSesion.Activa => "activa",
        EstadoDeSesion.Cerrada => "cerrada",
        EstadoDeSesion.Rechazada => "rechazada",
        _ => throw new ArgumentOutOfRangeException(nameof(estado)),
    };

    public static EstadoDeSesion EstadoDeNombre(string nombre) => nombre switch
    {
        "activa" => EstadoDeSesion.Activa,
        "cerrada" => EstadoDeSesion.Cerrada,
        "rechazada" => EstadoDeSesion.Rechazada,
        _ => throw new ArgumentOutOfRangeException(nameof(nombre), nombre, "Estado de sesión desconocido."),
    };
}
